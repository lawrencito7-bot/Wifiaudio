// Decodificador mínimo del protocolo VBAN (sub-protocolo de audio PCM).
// Sin dependencias de OBS ni de Windows, para poder probarlo por separado.
#pragma once

#include <cstddef>
#include <cstdint>
#include <cstring>
#include <string>
#include <vector>

namespace vban {

constexpr size_t kHeaderSize = 28;

inline const int kSampleRates[21] = {6000,  12000, 24000, 48000,  96000,  192000, 384000,
				     8000,  16000, 32000, 64000,  128000, 256000, 512000,
				     11025, 22050, 44100, 88200,  176400, 352800, 705600};

// Tamaño en bytes de cada tipo de dato VBAN: 0=u8, 1=s16, 2=s24, 3=s32, 4=f32, 5=f64
inline const int kBytesPerSample[6] = {1, 2, 3, 4, 4, 8};

struct Chunk {
	std::vector<float> pcm; // intercalado, 1 o 2 canales
	std::string stream;     // nombre del stream tal como viene en el paquete
	uint32_t counter = 0;   // contador de trama VBAN
	uint32_t frames = 0;
	int channels = 0; // canales de salida (1 = mono, 2 = estéreo)
	int sample_rate = 0;
};

inline float read_sample(const uint8_t *p, int dtype)
{
	switch (dtype) {
	case 0:
		return (static_cast<int>(p[0]) - 128) / 128.0f;
	case 1: {
		int16_t v;
		std::memcpy(&v, p, 2);
		return v / 32768.0f;
	}
	case 2: {
		uint32_t u = (static_cast<uint32_t>(p[0]) << 8) | (static_cast<uint32_t>(p[1]) << 16) |
			     (static_cast<uint32_t>(p[2]) << 24);
		int32_t v = static_cast<int32_t>(u) >> 8;
		return v / 8388608.0f;
	}
	case 3: {
		int32_t v;
		std::memcpy(&v, p, 4);
		return static_cast<float>(v / 2147483648.0);
	}
	case 4: {
		float v;
		std::memcpy(&v, p, 4);
		return v;
	}
	default: {
		double v;
		std::memcpy(&v, p, 8);
		return static_cast<float>(v);
	}
	}
}

// Devuelve true si el paquete es audio PCM VBAN válido y coincide con `want`
// (cadena vacía = aceptar cualquier nombre). Con más de 2 canales se usan los 2 primeros.
inline bool decode(const uint8_t *buf, int n, const std::string &want, Chunk &out)
{
	if (n < static_cast<int>(kHeaderSize) || std::memcmp(buf, "VBAN", 4) != 0)
		return false;
	if ((buf[4] & 0xE0) != 0) // 0 = audio; otros = serial/texto/servicio
		return false;
	int sr_idx = buf[4] & 0x1F;
	if (sr_idx >= 21)
		return false;
	int frames = buf[5] + 1;
	int ch = buf[6] + 1;
	uint8_t fmt = buf[7];
	if ((fmt & 0xF0) != 0) // solo códec PCM
		return false;
	int dtype = fmt & 0x07;
	if (dtype > 5)
		return false;

	char name[17];
	std::memcpy(name, buf + 8, 16);
	name[16] = 0;
	if (!want.empty() && want != name)
		return false;

	std::memcpy(&out.counter, buf + 24, 4); // little-endian en x86/x64
	out.stream = name;

	size_t bps = static_cast<size_t>(kBytesPerSample[dtype]);
	size_t need = kHeaderSize + static_cast<size_t>(frames) * ch * bps;
	if (static_cast<size_t>(n) < need)
		return false;

	int outch = (ch == 1) ? 1 : 2;
	out.frames = static_cast<uint32_t>(frames);
	out.channels = outch;
	out.sample_rate = kSampleRates[sr_idx];
	out.pcm.assign(static_cast<size_t>(frames) * outch, 0.0f);

	const uint8_t *p = buf + kHeaderSize;
	for (int i = 0; i < frames; i++) {
		for (int c = 0; c < ch; c++) {
			float v = read_sample(p, dtype);
			p += bps;
			if (c < outch)
				out.pcm[static_cast<size_t>(i) * outch + c] = v;
		}
	}
	return true;
}

// ---------------------------------------------------------------------------
// Confirmación de emparejamiento (extensión propia de WiFi Audio, no es VBAN estándar).
// El receptor responde al emisor con un paquete de 26 bytes:
//   0..3  "WACK"      4 versión (1)     5 banderas (bit0 = recibiendo)
//   6..21 nombre del stream (16 bytes, relleno con 0)
//   22..25 último contador de trama VBAN recibido (little-endian)
// ---------------------------------------------------------------------------
constexpr size_t kAckSize = 26;

inline size_t make_ack(const std::string &stream, uint32_t counter, uint8_t *out)
{
	std::memcpy(out, "WACK", 4);
	out[4] = 1;
	out[5] = 1;
	std::memset(out + 6, 0, 16);
	std::memcpy(out + 6, stream.data(), stream.size() < 16 ? stream.size() : 16);
	std::memcpy(out + 22, &counter, 4);
	return kAckSize;
}

} // namespace vban
