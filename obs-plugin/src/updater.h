// Actualización automática del plugin desde las releases oficiales de GitHub.
#pragma once

#include <string>

enum UpdatePhase {
	UPD_IDLE = 0,
	UPD_CHECKING,
	UPD_UPTODATE,
	UPD_DOWNLOADING,
	UPD_READY, // instalador descargado; se ejecuta cuando OBS se cierra
	UPD_ERROR,
};

struct UpdateState {
	int phase = UPD_IDLE;
	std::string version; // versión nueva (READY/DOWNLOADING) o actual (UPTODATE)
	std::string error;
};

// Busca la última release; si es más nueva, la descarga (si download_if_newer) y queda lista.
void updater_check_async(bool download_if_newer);
UpdateState updater_state();

// Preferencia "actualizar automáticamente al abrir OBS" (se guarda en la configuración del módulo).
bool updater_auto_enabled();
void updater_set_auto_enabled(bool enabled);

// Debe llamarse cuando OBS se está cerrando: lanza el instalador descargado, sin ventanas.
void updater_on_exit();
