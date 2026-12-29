/*
VBAN Audio Input - fuente de audio para OBS que recibe streams VBAN por red,
confirma el emparejamiento al emisor y muestra su estado (propiedades + dock).
Copyright (C) 2026 Lawrence

This program is free software; you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation; either version 2 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.
*/

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <winsock2.h>
#include <ws2tcpip.h>

#include <obs-module.h>
#include <obs-frontend-api.h>
#include <util/platform.h>
#include <plugin-support.h>

#include <QCheckBox>
#include <QLabel>
#include <QPushButton>
#include <QString>
#include <QTimer>
#include <QVBoxLayout>
#include <QWidget>

#include <atomic>
#include <mutex>
#include <string>
#include <thread>
#include <utility>
#include <vector>

#include "updater.h"
#include "vban.h"

OBS_DECLARE_MODULE()
OBS_MODULE_USE_DEFAULT_LOCALE(PLUGIN_NAME, "en-US")

namespace {

constexpr uint64_t kNsPerMs = 1000000ULL;
constexpr uint64_t kNsPerSec = 1000000000ULL;
constexpr uint64_t kSilenceResetNs = 500 * kNsPerMs;  // reinicia la línea de tiempo del audio
constexpr uint64_t kConnectedNs = 1500 * kNsPerMs;    // sin paquetes durante más de esto = conexión perdida
constexpr uint64_t kAckIntervalNs = 500 * kNsPerMs;   // cada cuánto se confirma al emisor

struct VbanSource {
	obs_source_t *source = nullptr;
	std::string stream;
	int port = 6980;
	int buffer_ms = 40;
	std::atomic<bool> running{false};
	std::thread worker;

	// Estado para las luces
	std::atomic<bool> bound{false};
	std::atomic<bool> ever_rx{false};
	std::atomic<uint64_t> last_rx_ns{0};
	std::mutex peer_mtx;
	std::string peer;
};

std::mutex g_reg_mtx;
std::vector<VbanSource *> g_sources;

// ---------------------------------------------------------------- estado
struct Status {
	int level; // 0 = verde (emparejado), 1 = ámbar (esperando), 2 = rojo (perdido / error)
	std::string text;
};

std::string subst(const char *tmpl, const std::string &a)
{
	std::string s = tmpl;
	auto pos = s.find("%1");
	if (pos != std::string::npos)
		s.replace(pos, 2, a);
	return s;
}

Status get_status(VbanSource *s)
{
	std::string peer;
	{
		std::lock_guard<std::mutex> lk(s->peer_mtx);
		peer = s->peer;
	}
	if (!s->bound.load())
		return {2, subst(obs_module_text("StPortBusy"), std::to_string(s->port))};

	uint64_t last = s->last_rx_ns.load();
	if (last != 0 && os_gettime_ns() - last < kConnectedNs)
		return {0, subst(obs_module_text("StPaired"), peer)};
	if (s->ever_rx.load())
		return {2, subst(obs_module_text("StLost"), peer)};
	return {1, obs_module_text("StWaiting")};
}

// ---------------------------------------------------------------- audio
void push_audio(VbanSource *s, uint64_t &next_ts, const vban::Chunk &c)
{
	if (next_ts == 0)
		next_ts = os_gettime_ns();

	obs_source_audio a = {};
	a.data[0] = reinterpret_cast<const uint8_t *>(c.pcm.data());
	a.frames = c.frames;
	a.speakers = (c.channels == 1) ? SPEAKERS_MONO : SPEAKERS_STEREO;
	a.format = AUDIO_FORMAT_FLOAT;
	a.samples_per_sec = static_cast<uint32_t>(c.sample_rate);
	a.timestamp = next_ts;
	obs_source_output_audio(s->source, &a);

	// Línea de tiempo continua: evita huecos por la variación de llegada de los paquetes.
	next_ts += static_cast<uint64_t>(c.frames) * kNsPerSec / static_cast<uint64_t>(c.sample_rate);
}

void worker_main(VbanSource *s, std::string want, int port, int buffer_ms)
{
	std::vector<uint8_t> buf(4096);

	while (s->running) {
		SOCKET sock = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
		bool ok = (sock != INVALID_SOCKET);

		if (ok) {
			sockaddr_in addr = {};
			addr.sin_family = AF_INET;
			addr.sin_addr.s_addr = htonl(INADDR_ANY);
			addr.sin_port = htons(static_cast<u_short>(port));
			if (bind(sock, reinterpret_cast<sockaddr *>(&addr), sizeof(addr)) == SOCKET_ERROR) {
				obs_log(LOG_WARNING, "no se pudo abrir el puerto UDP %d (en uso por otra aplicación?)",
					port);
				closesocket(sock);
				ok = false;
			}
		}
		if (!ok) {
			s->bound = false;
			for (int i = 0; i < 20 && s->running; i++)
				os_sleep_ms(100);
			continue;
		}
		s->bound = true;

		int rcvbuf = 1 << 20;
		setsockopt(sock, SOL_SOCKET, SO_RCVBUF, reinterpret_cast<const char *>(&rcvbuf), sizeof(rcvbuf));
		DWORD timeout_ms = 100;
		setsockopt(sock, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char *>(&timeout_ms),
			   sizeof(timeout_ms));
		obs_log(LOG_INFO, "escuchando VBAN en el puerto UDP %d (stream '%s')", port,
			want.empty() ? "*" : want.c_str());

		uint64_t next_ts = 0;
		uint64_t last_rx = 0;
		uint64_t last_ack = 0;
		uint64_t queued_ns = 0;
		bool prerolling = buffer_ms > 0;
		bool was_connected = false;
		std::vector<vban::Chunk> queue;

		while (s->running) {
			sockaddr_in from = {};
			int fromlen = sizeof(from);
			int n = recvfrom(sock, reinterpret_cast<char *>(buf.data()), static_cast<int>(buf.size()), 0,
					 reinterpret_cast<sockaddr *>(&from), &fromlen);
			uint64_t now = os_gettime_ns();

			if (n == SOCKET_ERROR) {
				int e = WSAGetLastError();
				if (e == WSAETIMEDOUT) {
					if (last_rx != 0 && now - last_rx > kSilenceResetNs) {
						// Sin paquetes durante un rato: reiniciar la línea de tiempo.
						next_ts = 0;
						last_rx = 0;
						queued_ns = 0;
						queue.clear();
						prerolling = buffer_ms > 0;
					}
					if (was_connected && now - s->last_rx_ns.load() >= kConnectedNs) {
						was_connected = false;
						obs_log(LOG_WARNING, "VBAN '%s': conexión perdida", want.c_str());
					}
					continue;
				}
				if (e == WSAECONNRESET)
					continue; // ICMP "puerto inalcanzable" en UDP; se ignora
				break;
			}

			vban::Chunk chunk;
			if (!vban::decode(buf.data(), n, want, chunk))
				continue;
			last_rx = now;
			s->last_rx_ns = now;
			s->ever_rx = true;

			// Quién nos envía: se guarda para las luces y se le confirma el emparejamiento.
			char ip[INET_ADDRSTRLEN] = {};
			inet_ntop(AF_INET, &from.sin_addr, ip, sizeof(ip));
			{
				std::lock_guard<std::mutex> lk(s->peer_mtx);
				if (s->peer != ip) {
					s->peer = ip;
					obs_log(LOG_INFO, "VBAN '%s': emisor %s", chunk.stream.c_str(), ip);
				}
			}
			if (!was_connected) {
				was_connected = true;
				obs_log(LOG_INFO, "VBAN '%s': emparejado con %s", chunk.stream.c_str(), ip);
			}
			if (now - last_ack >= kAckIntervalNs) {
				uint8_t ack[vban::kAckSize];
				vban::make_ack(chunk.stream, chunk.counter, ack);
				sendto(sock, reinterpret_cast<const char *>(ack), static_cast<int>(vban::kAckSize), 0,
				       reinterpret_cast<const sockaddr *>(&from), fromlen);
				last_ack = now;
			}

			if (prerolling) {
				queued_ns += static_cast<uint64_t>(chunk.frames) * kNsPerSec /
					     static_cast<uint64_t>(chunk.sample_rate);
				queue.push_back(std::move(chunk));
				if (queued_ns >= static_cast<uint64_t>(buffer_ms) * kNsPerMs) {
					for (const auto &q : queue)
						push_audio(s, next_ts, q);
					queue.clear();
					prerolling = false;
				}
			} else {
				push_audio(s, next_ts, chunk);
			}
		}
		closesocket(sock);
		s->bound = false;
	}
}

void start_worker(VbanSource *s)
{
	s->last_rx_ns = 0;
	s->ever_rx = false;
	s->running = true;
	s->worker = std::thread(worker_main, s, s->stream, s->port, s->buffer_ms);
}

void stop_worker(VbanSource *s)
{
	s->running = false;
	if (s->worker.joinable())
		s->worker.join();
}

void read_settings(VbanSource *s, obs_data_t *settings)
{
	s->stream = obs_data_get_string(settings, "stream");
	s->port = static_cast<int>(obs_data_get_int(settings, "port"));
	s->buffer_ms = static_cast<int>(obs_data_get_int(settings, "buffer_ms"));
}

// ---------------------------------------------------------------- fuente OBS
const char *src_get_name(void *)
{
	return obs_module_text("VBANAudioInput");
}

void *src_create(obs_data_t *settings, obs_source_t *source)
{
	auto *s = new VbanSource();
	s->source = source;
	read_settings(s, settings);
	{
		std::lock_guard<std::mutex> lk(g_reg_mtx);
		g_sources.push_back(s);
	}
	start_worker(s);
	return s;
}

void src_destroy(void *data)
{
	auto *s = static_cast<VbanSource *>(data);
	{
		std::lock_guard<std::mutex> lk(g_reg_mtx);
		for (auto it = g_sources.begin(); it != g_sources.end(); ++it) {
			if (*it == s) {
				g_sources.erase(it);
				break;
			}
		}
	}
	stop_worker(s);
	delete s;
}

void src_update(void *data, obs_data_t *settings)
{
	auto *s = static_cast<VbanSource *>(data);
	stop_worker(s);
	read_settings(s, settings);
	start_worker(s);
}

void src_defaults(obs_data_t *settings)
{
	obs_data_set_default_string(settings, "stream", "XR18LR");
	obs_data_set_default_int(settings, "port", 6980);
	obs_data_set_default_int(settings, "buffer_ms", 40);
}

bool refresh_clicked(obs_properties_t *, obs_property_t *, void *)
{
	return true; // devuelve true = OBS vuelve a construir las propiedades (con el estado actual)
}

obs_properties_t *src_properties(void *data)
{
	obs_properties_t *props = obs_properties_create();
	auto *s = static_cast<VbanSource *>(data);

	if (s) {
		Status st = get_status(s);
		const char *dot = (st.level == 0) ? "\xF0\x9F\x9F\xA2 " : (st.level == 1) ? "\xF0\x9F\x9F\xA1 " : "\xF0\x9F\x94\xB4 ";
		std::string line = std::string(dot) + st.text;

		// Un texto informativo muestra el valor guardado en los ajustes de la fuente.
		obs_data_t *settings = obs_source_get_settings(s->source);
		obs_data_set_string(settings, "status", line.c_str());
		obs_data_release(settings);

		obs_property_t *p = obs_properties_add_text(props, "status", obs_module_text("Status"), OBS_TEXT_INFO);
		obs_property_text_set_info_type(p, st.level == 2   ? OBS_TEXT_INFO_ERROR
						   : st.level == 1 ? OBS_TEXT_INFO_WARNING
								   : OBS_TEXT_INFO_NORMAL);
		obs_properties_add_button(props, "refresh", obs_module_text("Refresh"), refresh_clicked);
	}

	obs_properties_add_text(props, "stream", obs_module_text("StreamName"), OBS_TEXT_DEFAULT);
	obs_properties_add_int(props, "port", obs_module_text("Port"), 1024, 65535, 1);
	obs_properties_add_int_slider(props, "buffer_ms", obs_module_text("Buffer"), 0, 500, 5);
	return props;
}

obs_source_info g_info;

// ---------------------------------------------------------------- dock con luces
class StatusDock : public QWidget {
public:
	explicit StatusDock(QWidget *parent = nullptr) : QWidget(parent)
	{
		auto *layout = new QVBoxLayout(this);
		label_ = new QLabel(this);
		label_->setTextFormat(Qt::RichText);
		label_->setWordWrap(true);
		label_->setAlignment(Qt::AlignTop | Qt::AlignLeft);
		layout->addWidget(label_);

		updateLabel_ = new QLabel(this);
		updateLabel_->setWordWrap(true);
		layout->addWidget(updateLabel_);

		auto *autoBox = new QCheckBox(QString::fromUtf8(obs_module_text("UpdAuto")), this);
		autoBox->setChecked(updater_auto_enabled());
		QObject::connect(autoBox, &QCheckBox::toggled, [](bool on) { updater_set_auto_enabled(on); });
		layout->addWidget(autoBox);

		auto *checkBtn = new QPushButton(QString::fromUtf8(obs_module_text("UpdCheck")), this);
		QObject::connect(checkBtn, &QPushButton::clicked, []() { updater_check_async(true); });
		layout->addWidget(checkBtn);

		layout->addStretch(1);

		timer_ = new QTimer(this);
		QObject::connect(timer_, &QTimer::timeout, [this]() { refresh(); });
		timer_->start(500);
		refresh();
	}

private:
	void refresh()
	{
		QString html;
		{
			std::lock_guard<std::mutex> lk(g_reg_mtx);
			for (VbanSource *s : g_sources) {
				Status st = get_status(s);
				QString color = QString::fromLatin1(st.level == 0   ? "#2ecc40"
								    : st.level == 1 ? "#ffb000"
										    : "#ff4136");
				QString name = QString::fromStdString(s->stream.empty() ? std::string("*") : s->stream);
				QString text = QString::fromStdString(st.text);
				html += QString::fromLatin1("<p><span style='color:") + color +
					QString::fromLatin1(";font-size:20px'>&#9679;</span> <b>") + name.toHtmlEscaped() +
					QString::fromLatin1("</b> &middot; UDP ") + QString::number(s->port) +
					QString::fromLatin1("<br/>") + text.toHtmlEscaped() + QString::fromLatin1("</p>");
			}
		}
		if (html.isEmpty())
			html = QString::fromUtf8(obs_module_text("DockEmpty")).toHtmlEscaped();
		label_->setText(html);

		// Estado de la actualización
		UpdateState us = updater_state();
		QString v = QString::fromStdString(us.version);
		QString text;
		switch (us.phase) {
		case UPD_CHECKING:
			text = QString::fromUtf8(obs_module_text("UpdChecking"));
			break;
		case UPD_DOWNLOADING:
			text = QString::fromUtf8(obs_module_text("UpdDownloading")).arg(v);
			break;
		case UPD_READY:
			text = QString::fromUtf8(obs_module_text("UpdReady")).arg(v);
			break;
		case UPD_ERROR:
			text = QString::fromUtf8(obs_module_text("UpdError")).arg(QString::fromStdString(us.error));
			break;
		case UPD_UPTODATE:
			text = QString::fromUtf8(obs_module_text("UpdUpToDate")).arg(v);
			break;
		default:
			text = us.version.empty() ? QString() : QString::fromUtf8(obs_module_text("UpdAvailable")).arg(v);
			break;
		}
		updateLabel_->setText(text);
	}

	QLabel *label_ = nullptr;
	QLabel *updateLabel_ = nullptr;
	QTimer *timer_ = nullptr;
};

bool g_dock_added = false;

void on_frontend_event(enum obs_frontend_event event, void *)
{
	if (event == OBS_FRONTEND_EVENT_FINISHED_LOADING && !g_dock_added) {
		g_dock_added = true;
		obs_frontend_add_dock_by_id("wifiaudio_vban_status", obs_module_text("DockTitle"), new StatusDock());
		// Al abrir OBS: busca la última release (y la descarga si la actualización automática está activa).
		updater_check_async(updater_auto_enabled());
	} else if (event == OBS_FRONTEND_EVENT_EXIT) {
		// OBS se cierra: si hay una actualización descargada, se instala cuando el proceso termine.
		updater_on_exit();
	}
}

} // namespace

bool obs_module_load(void)
{
	WSADATA wsa;
	if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) {
		obs_log(LOG_ERROR, "WSAStartup falló");
		return false;
	}

	g_info = {};
	g_info.id = "vban_audio_input";
	g_info.type = OBS_SOURCE_TYPE_INPUT;
	g_info.output_flags = OBS_SOURCE_AUDIO | OBS_SOURCE_DO_NOT_DUPLICATE;
	g_info.icon_type = OBS_ICON_TYPE_AUDIO_INPUT;
	g_info.get_name = src_get_name;
	g_info.create = src_create;
	g_info.destroy = src_destroy;
	g_info.update = src_update;
	g_info.get_defaults = src_defaults;
	g_info.get_properties = src_properties;
	obs_register_source(&g_info);

	obs_frontend_add_event_callback(on_frontend_event, nullptr);

	obs_log(LOG_INFO, "plugin cargado (versión %s)", PLUGIN_VERSION);
	return true;
}

void obs_module_unload(void)
{
	obs_frontend_remove_event_callback(on_frontend_event, nullptr);
	WSACleanup();
	obs_log(LOG_INFO, "plugin descargado");
}
