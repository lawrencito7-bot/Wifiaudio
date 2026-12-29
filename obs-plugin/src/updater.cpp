#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <winhttp.h>
#include <bcrypt.h>

#include <obs-module.h>
#include <util/platform.h>
#include <plugin-support.h>

#include <atomic>
#include <cctype>
#include <cstdio>
#include <fstream>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

#include "updater.h"

namespace {

const char *kRepoApi = "https://api.github.com/repos/lawrencito7-bot/Wifiaudio/releases/latest";
const char *kAssetPrefix = "WifiAudio-OBS-Plugin-Setup-";

std::mutex g_mtx;
UpdateState g_state;
std::wstring g_installer;
std::atomic<bool> g_busy{false};
std::atomic<int> g_auto{-1}; // -1 = sin leer todavía

void set_state(int phase, const std::string &version = "", const std::string &error = "")
{
	std::lock_guard<std::mutex> lk(g_mtx);
	g_state.phase = phase;
	g_state.version = version;
	g_state.error = error;
}

std::wstring widen(const std::string &s)
{
	if (s.empty())
		return L"";
	int n = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), static_cast<int>(s.size()), nullptr, 0);
	std::wstring w(static_cast<size_t>(n), L'\0');
	MultiByteToWideChar(CP_UTF8, 0, s.c_str(), static_cast<int>(s.size()), w.data(), n);
	return w;
}

// ---------------------------------------------------------------- versiones
bool parse_version(const std::string &text, int out[3])
{
	const char *p = text.c_str();
	if (*p == 'v' || *p == 'V')
		p++;
	out[0] = out[1] = out[2] = 0;
	return std::sscanf(p, "%d.%d.%d", &out[0], &out[1], &out[2]) >= 2;
}

bool is_newer(const std::string &latest, const std::string &current)
{
	int a[3], b[3];
	if (!parse_version(latest, a) || !parse_version(current, b))
		return false;
	for (int i = 0; i < 3; i++) {
		if (a[i] != b[i])
			return a[i] > b[i];
	}
	return false;
}

// ---------------------------------------------------------------- HTTP (WinHTTP)
// Descarga `url` (sigue redirecciones). Si `file` no está vacío escribe ahí; si no, en `body`.
// Devuelve el código HTTP, o 0 si falló la conexión.
int http_get(const std::string &url, std::string *body, const std::wstring &file)
{
	std::wstring wurl = widen(url);
	URL_COMPONENTS uc = {};
	uc.dwStructSize = sizeof(uc);
	wchar_t host[256] = {};
	wchar_t path[2048] = {};
	uc.lpszHostName = host;
	uc.dwHostNameLength = 255;
	uc.lpszUrlPath = path;
	uc.dwUrlPathLength = 2047;
	if (!WinHttpCrackUrl(wurl.c_str(), 0, 0, &uc))
		return 0;

	std::string agent = std::string("WifiAudio-OBS-Plugin/") + PLUGIN_VERSION;
	HINTERNET session = WinHttpOpen(widen(agent).c_str(), WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY,
					WINHTTP_NO_PROXY_NAME, WINHTTP_NO_PROXY_BYPASS, 0);
	if (!session)
		return 0;
	WinHttpSetTimeouts(session, 10000, 10000, 30000, 60000);

	int status = 0;
	HINTERNET conn = WinHttpConnect(session, host, uc.nPort, 0);
	HINTERNET req = nullptr;
	if (conn) {
		DWORD flags = (uc.nScheme == INTERNET_SCHEME_HTTPS) ? WINHTTP_FLAG_SECURE : 0;
		req = WinHttpOpenRequest(conn, L"GET", path, nullptr, WINHTTP_NO_REFERER,
					 WINHTTP_DEFAULT_ACCEPT_TYPES, flags);
	}
	if (req) {
		WinHttpAddRequestHeaders(req, L"Accept: application/vnd.github+json", static_cast<DWORD>(-1),
					 WINHTTP_ADDREQ_FLAG_ADD);
		if (WinHttpSendRequest(req, WINHTTP_NO_ADDITIONAL_HEADERS, 0, WINHTTP_NO_REQUEST_DATA, 0, 0, 0) &&
		    WinHttpReceiveResponse(req, nullptr)) {
			DWORD code = 0;
			DWORD size = sizeof(code);
			WinHttpQueryHeaders(req, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER,
					    WINHTTP_HEADER_NAME_BY_INDEX, &code, &size, WINHTTP_NO_HEADER_INDEX);
			status = static_cast<int>(code);

			if (status == 200) {
				std::ofstream out;
				if (!file.empty())
					out.open(file, std::ios::binary | std::ios::trunc);
				std::vector<char> buf(64 * 1024);
				for (;;) {
					DWORD avail = 0;
					if (!WinHttpQueryDataAvailable(req, &avail) || avail == 0)
						break;
					if (avail > buf.size())
						avail = static_cast<DWORD>(buf.size());
					DWORD read = 0;
					if (!WinHttpReadData(req, buf.data(), avail, &read) || read == 0)
						break;
					if (!file.empty())
						out.write(buf.data(), read);
					else if (body)
						body->append(buf.data(), read);
				}
				if (!file.empty() && !out.good())
					status = 0;
			}
		}
	}
	if (req)
		WinHttpCloseHandle(req);
	if (conn)
		WinHttpCloseHandle(conn);
	WinHttpCloseHandle(session);
	return status;
}

// ---------------------------------------------------------------- SHA-256 (CNG)
std::string sha256_file(const std::wstring &path)
{
	std::ifstream in(path, std::ios::binary);
	if (!in)
		return "";

	BCRYPT_ALG_HANDLE alg = nullptr;
	BCRYPT_HASH_HANDLE hash = nullptr;
	std::string result;
	if (BCryptOpenAlgorithmProvider(&alg, BCRYPT_SHA256_ALGORITHM, nullptr, 0) != 0)
		return "";

	DWORD obj_len = 0, cb = 0;
	BCryptGetProperty(alg, BCRYPT_OBJECT_LENGTH, reinterpret_cast<PUCHAR>(&obj_len), sizeof(obj_len), &cb, 0);
	std::vector<UCHAR> obj(obj_len);
	if (BCryptCreateHash(alg, &hash, obj.data(), obj_len, nullptr, 0, 0) == 0) {
		std::vector<char> buf(64 * 1024);
		while (in) {
			in.read(buf.data(), static_cast<std::streamsize>(buf.size()));
			std::streamsize n = in.gcount();
			if (n > 0)
				BCryptHashData(hash, reinterpret_cast<PUCHAR>(buf.data()), static_cast<ULONG>(n), 0);
		}
		UCHAR digest[32] = {};
		if (BCryptFinishHash(hash, digest, sizeof(digest), 0) == 0) {
			char hex[3];
			for (UCHAR b : digest) {
				std::snprintf(hex, sizeof(hex), "%02x", b);
				result += hex;
			}
		}
		BCryptDestroyHash(hash);
	}
	BCryptCloseAlgorithmProvider(alg, 0);
	return result;
}

std::string lower(std::string s)
{
	for (char &c : s)
		c = static_cast<char>(std::tolower(static_cast<unsigned char>(c)));
	return s;
}

// ---------------------------------------------------------------- trabajo de comprobación
void check_worker(bool download)
{
	set_state(UPD_CHECKING);

	std::string body;
	int code = http_get(kRepoApi, &body, L"");
	if (code == 404) { // todavía no hay releases
		set_state(UPD_UPTODATE, PLUGIN_VERSION);
		g_busy = false;
		return;
	}
	if (code != 200) {
		set_state(UPD_ERROR, "", code == 0 ? "sin conexión" : "HTTP " + std::to_string(code));
		g_busy = false;
		return;
	}

	obs_data_t *rel = obs_data_create_from_json(body.c_str());
	if (!rel) {
		set_state(UPD_ERROR, "", "respuesta no válida");
		g_busy = false;
		return;
	}

	std::string tag = obs_data_get_string(rel, "tag_name");
	std::string asset_name, asset_url, digest;
	obs_data_array_t *assets = obs_data_get_array(rel, "assets");
	if (assets) {
		size_t n = obs_data_array_count(assets);
		for (size_t i = 0; i < n; i++) {
			obs_data_t *a = obs_data_array_item(assets, i);
			std::string name = obs_data_get_string(a, "name");
			if (name.rfind(kAssetPrefix, 0) == 0 && name.size() > 4 &&
			    name.compare(name.size() - 4, 4, ".exe") == 0) {
				asset_name = name;
				asset_url = obs_data_get_string(a, "browser_download_url");
				digest = obs_data_get_string(a, "digest");
			}
			obs_data_release(a);
			if (!asset_name.empty())
				break;
		}
		obs_data_array_release(assets);
	}
	obs_data_release(rel);

	std::string latest = tag;
	if (!latest.empty() && (latest[0] == 'v' || latest[0] == 'V'))
		latest.erase(0, 1);

	if (!is_newer(latest, PLUGIN_VERSION) || asset_url.empty()) {
		set_state(UPD_UPTODATE, PLUGIN_VERSION);
		g_busy = false;
		return;
	}

	obs_log(LOG_INFO, "hay una versión nueva del plugin: %s (instalada: %s)", latest.c_str(), PLUGIN_VERSION);
	if (!download) {
		set_state(UPD_IDLE, latest);
		g_busy = false;
		return;
	}

	set_state(UPD_DOWNLOADING, latest);
	wchar_t tmp[MAX_PATH] = {};
	GetTempPathW(MAX_PATH, tmp);
	std::wstring dir = std::wstring(tmp) + L"WifiAudioUpdate\\";
	CreateDirectoryW(dir.c_str(), nullptr);
	std::wstring file = dir + widen(asset_name);

	int dl = http_get(asset_url, nullptr, file);
	if (dl != 200) {
		set_state(UPD_ERROR, latest, "descarga fallida (" + std::to_string(dl) + ")");
		g_busy = false;
		return;
	}
	if (digest.rfind("sha256:", 0) == 0) {
		std::string want = lower(digest.substr(7));
		std::string have = sha256_file(file);
		if (have != want) {
			DeleteFileW(file.c_str());
			set_state(UPD_ERROR, latest, "la descarga no coincide con su huella SHA-256");
			obs_log(LOG_ERROR, "actualización descartada: SHA-256 distinto");
			g_busy = false;
			return;
		}
	}

	{
		std::lock_guard<std::mutex> lk(g_mtx);
		g_installer = file;
	}
	set_state(UPD_READY, latest);
	obs_log(LOG_INFO, "actualización %s descargada; se instalará al cerrar OBS", latest.c_str());
	g_busy = false;
}

std::string config_file()
{
	char *dir = obs_module_config_path("");
	if (dir) {
		os_mkdirs(dir);
		bfree(dir);
	}
	char *p = obs_module_config_path("config.json");
	std::string s = p ? p : "";
	bfree(p);
	return s;
}

} // namespace

void updater_check_async(bool download_if_newer)
{
	bool expected = false;
	if (!g_busy.compare_exchange_strong(expected, true))
		return; // ya hay una comprobación en curso
	std::thread(check_worker, download_if_newer).detach();
}

UpdateState updater_state()
{
	std::lock_guard<std::mutex> lk(g_mtx);
	return g_state;
}

bool updater_auto_enabled()
{
	if (g_auto.load() < 0) {
		bool value = true; // por defecto activado
		std::string f = config_file();
		if (!f.empty()) {
			obs_data_t *d = obs_data_create_from_json_file_safe(f.c_str(), "bak");
			if (d) {
				if (obs_data_has_user_value(d, "auto_update"))
					value = obs_data_get_bool(d, "auto_update");
				obs_data_release(d);
			}
		}
		g_auto = value ? 1 : 0;
	}
	return g_auto.load() == 1;
}

void updater_set_auto_enabled(bool enabled)
{
	g_auto = enabled ? 1 : 0;
	std::string f = config_file();
	if (f.empty())
		return;
	obs_data_t *d = obs_data_create();
	obs_data_set_bool(d, "auto_update", enabled);
	obs_data_save_json_safe(d, f.c_str(), "tmp", "bak");
	obs_data_release(d);
}

void updater_on_exit()
{
	std::wstring installer;
	{
		std::lock_guard<std::mutex> lk(g_mtx);
		if (g_state.phase != UPD_READY || g_installer.empty())
			return;
		installer = g_installer;
	}

	// Se escapan las comillas simples para PowerShell.
	std::wstring quoted;
	for (wchar_t c : installer) {
		quoted += c;
		if (c == L'\'')
			quoted += L'\'';
	}

	// Espera a que OBS termine (así la DLL ya no está en uso) y entonces instala sin ventanas.
	std::wstring cmd = L"powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -Command \"" +
			   std::wstring(L"Wait-Process -Id ") + std::to_wstring(GetCurrentProcessId()) +
			   L" -ErrorAction SilentlyContinue; Start-Process -FilePath '" + quoted +
			   L"' -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART'\"";

	STARTUPINFOW si = {};
	si.cb = sizeof(si);
	PROCESS_INFORMATION pi = {};
	if (CreateProcessW(nullptr, cmd.data(), nullptr, nullptr, FALSE,
			   CREATE_NO_WINDOW | DETACHED_PROCESS | CREATE_NEW_PROCESS_GROUP, nullptr, nullptr, &si, &pi)) {
		CloseHandle(pi.hThread);
		CloseHandle(pi.hProcess);
		obs_log(LOG_INFO, "actualización del plugin programada para cuando OBS termine de cerrarse");
	} else {
		obs_log(LOG_WARNING, "no se pudo programar la actualización del plugin");
	}
}
