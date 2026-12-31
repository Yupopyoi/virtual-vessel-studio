// VirtualVessel.Encode.Native: the stream video encoded to H.264 in an MP4 file through Media
// Foundation's Sink Writer, with a hardware encoder when the system has one (recording detailed design).
//
// The caller pushes BGRA frames from one thread; they are copied into a few slots and encoded on a
// thread of the encoder's own, so the caller never waits for the encoder. A push with no free slot is
// dropped and counted. Times are QPC values (QueryPerformanceCounter), the clock the whole application
// shares; the file's timeline starts at the first frame.

#ifndef VV_ENCODE_H
#define VV_ENCODE_H

#include <stdint.h>
#include <wchar.h>

#if defined(VV_ENCODE_EXPORTS)
#define VV_ENCODE_API __declspec(dllexport)
#else
#define VV_ENCODE_API __declspec(dllimport)
#endif

#ifdef __cplusplus
extern "C"
{
#endif

// 2: the codec is chosen (H.264 or AV1) and the open call takes a configuration struct.
// 3: an AAC audio track read from the audio engine's stream tap; stats gain the audio's frames and offset.
// 4: the file is fragmented while it is written; a file a crash left is finished with vv_encode_finish_file.
#define VV_ENCODE_API_VERSION 4

#define VV_ENCODE_OK 0
#define VV_ENCODE_INVALID_ARGUMENT (-1)
#define VV_ENCODE_OUT_OF_MEMORY (-2)
#define VV_ENCODE_SYSTEM_ERROR (-3)
#define VV_ENCODE_DROPPED 1
#define VV_ENCODE_FRAGMENTED 2     // Closed well, but the file stays fragmented: it plays, and some editors do not read it.
#define VV_ENCODE_NOT_FRAGMENTED 3 // Already an ordinary file, or not one of this encoder's; unchanged.
#define VV_ENCODE_EMPTY 4          // Ended before anything that can be played was written.

typedef struct vv_encoder vv_encoder;

#define VV_ENCODE_CODEC_H264 0
#define VV_ENCODE_CODEC_AV1 1

// The audio engine's stream tap (vv_audio_stream_tap.read): copies up to `frames` stereo float frames at
// 48 kHz of the stream bus, ending no later than `until_qpc`, returns how many, and writes the QPC of the first.
typedef int32_t (*vv_encode_audio_read)(void* context, float* out, int32_t frames, int64_t until_qpc, int64_t* first_qpc);

typedef struct vv_encode_config
{
    const wchar_t* path;     // The MP4 file to write.
    int32_t width;           // Even.
    int32_t height;          // Even.
    int32_t fps;
    int32_t bitrate;         // Bits per second.
    int32_t codec;           // VV_ENCODE_CODEC_*. H.264 is written in the High profile.
    int32_t audio_bitrate;   // AAC in bits per second (96, 128, 160, or 192 kbit/s); ignored without audio.
    vv_encode_audio_read audio_read; // Null for a video-only file.
    void* audio_context;
} vv_encode_config;

typedef struct vv_encode_stats
{
    int64_t pushed;          // Frames handed in.
    int64_t written;         // Frames the Sink Writer accepted.
    int64_t dropped;         // Frames dropped because no slot was free.
    int64_t last_write_us;   // How long the last WriteSample took, in microseconds.
    int64_t max_write_us;    // The longest WriteSample.
    int64_t total_write_us;  // All WriteSample time together.
    int32_t last_error;      // The last failing HRESULT, or 0.
    int32_t hardware;        // 1 when the Sink Writer reports a hardware encoder in use, else 0.
    int64_t audio_frames;    // Audio frames written (48 kHz).
    int64_t av_offset_us;    // Where the audio ends against the video at the last write, in microseconds; positive is ahead.
    int64_t audio_silence_frames; // Silence written where the bus had a gap or fell more than a second behind.
} vv_encode_stats;

VV_ENCODE_API int32_t vv_encode_api_version(void);

// 1 when the system has a hardware encoder for the codec (VV_ENCODE_CODEC_*), else 0.
VV_ENCODE_API int32_t vv_encode_hardware_available(int32_t codec);

// Opens an MP4 file and starts the encoding thread. The video is tagged BT.709, limited range.
VV_ENCODE_API int32_t vv_encode_open(const vv_encode_config* config, vv_encoder** encoder);

// Copies one BGRA frame (rows bottom to top, as Unity reads them back) taken at qpc for encoding.
// Returns VV_ENCODE_DROPPED when every slot is still waiting for the encoder.
VV_ENCODE_API int32_t vv_encode_push_video(vv_encoder* encoder, const uint8_t* bgra, int32_t length, int64_t qpc);

VV_ENCODE_API int32_t vv_encode_get_stats(vv_encoder* encoder, vv_encode_stats* stats);

// Encodes what is waiting, finishes the file, and frees the encoder. A file without any frame is deleted.
VV_ENCODE_API int32_t vv_encode_close(vv_encoder* encoder);

// Makes an ordinary MP4, in place, of a file whose recording ended without vv_encode_close (a crash, a power cut), and
// writes how long it is. Needs no encoder. Returns VV_ENCODE_OK, VV_ENCODE_NOT_FRAGMENTED, VV_ENCODE_EMPTY, or
// VV_ENCODE_SYSTEM_ERROR when it cannot be read or written, which leaves it as it was.
VV_ENCODE_API int32_t vv_encode_finish_file(const wchar_t* path, int64_t* duration_ms);

#ifdef __cplusplus
}
#endif

#endif
