/*
VBAN Audio Input - fuente de audio para OBS que recibe streams VBAN por red.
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
#include <winsock2.h>
#include <ws2tcpip.h>

#include <obs-module.h>
#include <util/platform.h>
#include <plugin-support.h>

#include <atomic>
#include <string>
#include <thread>
#include <utility>
#include <vector>

#include "vban.h"

OBS_DECLARE_MODULE()
OBS_MODULE_USE_DEFAULT_LOCALE(PLUGIN_NAME, "en-US")

namespace {

constexpr uint64_t kNsPerMs = 1000000ULL;
constexpr uint64_t kNsPerSec = 1000000000ULL;
constexpr uint64_t kSilenceResetNs = 500 * kNsPerMs;

struct VbanSource {
	obs_source_t *source = nullptr;
	std::string stream;
	int port = 6980;
	int buffer_ms = 40;
	std::atomic<bool> running{false};
	std::thread worker;
};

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
			for (int i = 0; i < 20 && s->running; i++)
				os_sleep_ms(100);
			continue;
		}

		int rcvbuf = 1 << 20;
		setsockopt(sock, SOL_SOCKET, SO_RCVBUF, reinterpret_cast<const char *>(&rcvbuf), sizeof(rcvbuf));
		DWORD timeout_ms = 100;
		setsockopt(sock, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char *>(&timeout_ms),
			   sizeof(timeout_ms));
		obs_log(LOG_INFO, "escuchando VBAN en el puerto UDP %d (stream '%s')", port,
			want.empty() ? "*" : want.c_str());

		uint64_t next_ts = 0;
		uint64_t last_rx = 0;
		uint64_t queued_ns = 0;
		bool prerolling = buffer_ms > 0;
		std::vector<vban::Chunk> queue;

		while (s->running) {
			int n = recvfrom(sock, reinterpret_cast<char *>(buf.data()), static_cast<int>(buf.size()), 0,
					 nullptr, nullptr);
			uint64_t now = os_gettime_ns();

			if (n == SOCKET_ERROR) {
				int e = WSAGetLastError();
				if (e == WSAETIMEDOUT) {
					// Sin paquetes durante un rato: reiniciar la línea de tiempo.
					if (last_rx != 0 && now - last_rx > kSilenceResetNs) {
						next_ts = 0;
						last_rx = 0;
						queued_ns = 0;
						queue.clear();
						prerolling = buffer_ms > 0;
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
	}
}

void start_worker(VbanSource *s)
{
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

const char *src_get_name(void *)
{
	return obs_module_text("VBANAudioInput");
}

void *src_create(obs_data_t *settings, obs_source_t *source)
{
	auto *s = new VbanSource();
	s->source = source;
	read_settings(s, settings);
	start_worker(s);
	return s;
}

void src_destroy(void *data)
{
	auto *s = static_cast<VbanSource *>(data);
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

obs_properties_t *src_properties(void *)
{
	obs_properties_t *props = obs_properties_create();
	obs_properties_add_text(props, "stream", obs_module_text("StreamName"), OBS_TEXT_DEFAULT);
	obs_properties_add_int(props, "port", obs_module_text("Port"), 1024, 65535, 1);
	obs_properties_add_int_slider(props, "buffer_ms", obs_module_text("Buffer"), 0, 500, 5);
	return props;
}

obs_source_info g_info;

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

	obs_log(LOG_INFO, "plugin cargado (versión %s)", PLUGIN_VERSION);
	return true;
}

void obs_module_unload(void)
{
	WSACleanup();
	obs_log(LOG_INFO, "plugin descargado");
}
