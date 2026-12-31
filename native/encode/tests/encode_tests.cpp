// Encodes synthetic frames to a temporary MP4 with each codec the system has a hardware encoder for, at
// the stream's size and rate, measures the encoder, and reads the file back to check its format: the
// codec, the H.264 profile, and the color tags. Then checks that an encoder closed without frames leaves
// no file, and that a bad configuration is refused. A copy taken while recording stands for what a power cut leaves:
// it is finished into an ordinary file.

#include "vv_encode.h"

#include "vv_audio_track.h"
#include "vv_mp4_index.h"

#include <windows.h>

#include <codecapi.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <fstream>
#include <iterator>
#include <string>
#include <thread>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace
{
    constexpr int32_t Width = 1920;
    constexpr int32_t Height = 1080;
    constexpr int32_t Fps = 30;

    std::wstring TempPath(const wchar_t* name)
    {
        wchar_t folder[MAX_PATH];
        GetTempPathW(MAX_PATH, folder);
        return std::wstring(folder) + name;
    }

    // The file's video type as a player sees it: the subtype, the profile, the matrix, and the range.
    bool ReadFormat(const std::wstring& path, GUID& subtype, UINT32& profile, UINT32& matrix, UINT32& range)
    {
        ComPtr<IMFSourceReader> reader;
        if (FAILED(MFCreateSourceReaderFromURL(path.c_str(), nullptr, &reader)))
        {
            return false;
        }

        ComPtr<IMFMediaType> type;
        if (FAILED(reader->GetNativeMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), 0, &type)))
        {
            return false;
        }

        type->GetGUID(MF_MT_SUBTYPE, &subtype);
        profile = MFGetAttributeUINT32(type.Get(), MF_MT_MPEG2_PROFILE, 0);
        matrix = MFGetAttributeUINT32(type.Get(), MF_MT_YUV_MATRIX, 0);
        range = MFGetAttributeUINT32(type.Get(), MF_MT_VIDEO_NOMINAL_RANGE, 0);
        return true;
    }

    // A stand-in for the audio engine's stream tap: a continuous 440 Hz tone timed on the QPC clock, which
    // began half a second before the recording, so the encoder must leave out what came before its first frame.
    struct ToneTap
    {
        int64_t anchor = 0;
        int64_t frequency = 1;
        int64_t read = 0;

        static int32_t Read(void* context, float* out, int32_t frames, int64_t until_qpc, int64_t* first_qpc)
        {
            auto* tap = static_cast<ToneTap*>(context);
            LARGE_INTEGER now;
            QueryPerformanceCounter(&now);
            int64_t until = until_qpc < now.QuadPart ? until_qpc : now.QuadPart;
            int64_t available = until < tap->anchor ? 0 : ((until - tap->anchor) * vv::encode::AudioRate) / tap->frequency + 1;
            int64_t count = available - tap->read;
            count = count < frames ? count : frames;
            if (count <= 0)
            {
                return 0;
            }

            *first_qpc = tap->anchor + ((tap->read * tap->frequency) / vv::encode::AudioRate);
            for (int64_t i = 0; i < count; i++)
            {
                float value = 0.5f * std::sin(static_cast<float>(tap->read + i) * 2.0f * 3.14159265f * 440.0f / vv::encode::AudioRate);
                out[i * 2] = value;
                out[(i * 2) + 1] = value;
            }

            tap->read += count;
            return static_cast<int32_t>(count);
        }
    };

    // The file's audio as a player reads it: the first sample's time and the total, in 100 ns units.
    bool ReadAudio(const std::wstring& path, GUID& subtype, int64_t& first, int64_t& end)
    {
        ComPtr<IMFSourceReader> reader;
        if (FAILED(MFCreateSourceReaderFromURL(path.c_str(), nullptr, &reader)))
        {
            return false;
        }

        ComPtr<IMFMediaType> type;
        if (FAILED(reader->GetNativeMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_AUDIO_STREAM), 0, &type)))
        {
            return false;
        }

        type->GetGUID(MF_MT_SUBTYPE, &subtype);
        first = -1;
        end = 0;
        for (;;)
        {
            DWORD flags = 0;
            LONGLONG time = 0;
            ComPtr<IMFSample> sample;
            if (FAILED(reader->ReadSample(static_cast<DWORD>(MF_SOURCE_READER_FIRST_AUDIO_STREAM), 0, nullptr, &flags, &time, &sample)) || (flags & MF_SOURCE_READERF_ENDOFSTREAM))
            {
                break;
            }

            if (sample)
            {
                LONGLONG duration = 0;
                sample->GetSampleDuration(&duration);
                first = first < 0 ? time : first;
                end = time + duration;
            }
        }

        return first >= 0;
    }

    vv::mp4::Bytes ReadAll(const std::wstring& path)
    {
        std::ifstream file(path.c_str(), std::ios::binary);
        return vv::mp4::Bytes(std::istreambuf_iterator<char>(file), std::istreambuf_iterator<char>());
    }

    void WriteAll(const std::wstring& path, const vv::mp4::Bytes& bytes)
    {
        std::ofstream file(path.c_str(), std::ios::binary | std::ios::trunc);
        file.write(reinterpret_cast<const char*>(bytes.data()), static_cast<std::streamsize>(bytes.size()));
    }

    // Whether the bytes are an ordinary file: its data, then one index at the very end, and no fragments.
    bool IsOrdinary(const vv::mp4::Bytes& bytes)
    {
        std::vector<vv::mp4::Box> boxes = vv::mp4::Children(bytes.data(), bytes.size());
        size_t covered = 0;
        int data = 0;
        for (const vv::mp4::Box& box : boxes)
        {
            covered += box.size;
            data += box.type == vv::mp4::Type("mdat") ? 1 : 0;
            if (box.type == vv::mp4::Type("moof"))
            {
                return false;
            }
        }

        return covered == bytes.size() && data == 1 && boxes.back().type == vv::mp4::Type("moov") && vv::mp4::Child(boxes.back(), vv::mp4::Type("mvex")).type == 0;
    }

    // The number of video samples that can be read, and the end of the last one.
    int ReadVideo(const std::wstring& path, int64_t& end)
    {
        end = 0;
        ComPtr<IMFSourceReader> reader;
        if (FAILED(MFCreateSourceReaderFromURL(path.c_str(), nullptr, &reader)))
        {
            return 0;
        }

        int count = 0;
        for (;;)
        {
            DWORD flags = 0;
            LONGLONG time = 0;
            ComPtr<IMFSample> sample;
            if (FAILED(reader->ReadSample(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), 0, nullptr, &flags, &time, &sample)) || (flags & MF_SOURCE_READERF_ENDOFSTREAM))
            {
                return count;
            }

            if (sample)
            {
                LONGLONG duration = 0;
                sample->GetSampleDuration(&duration);
                count++;
                end = std::max<int64_t>(end, time + duration);
            }
        }
    }

    // The ordinary index is made only of what the file holds.
    bool Fragments()
    {
        using namespace vv::mp4;
        Bytes moof;
        AppendBox(moof, Type("moof"), [&] {
            AppendBox(moof, Type("traf"), [&] {
                AppendBox(moof, Type("tfhd"), [&] { Append32(moof, 1); Append32(moof, 7); Append64(moof, 1000); });
                AppendBox(moof, Type("trun"), [&] {
                    Append32(moof, 0x01000F01);
                    Append32(moof, 2);
                    Append32(moof, 50);
                    for (uint32_t i = 0; i < 2; i++)
                    {
                        Append32(moof, 1000);
                        Append32(moof, 300 + i);
                        Append32(moof, i == 0 ? 0 : 0x10000);
                        Append32(moof, static_cast<uint32_t>(-5));
                    }
                });
            });
        });
        Tracks tracks;
        bool ok = ReadFragment(moof.data(), moof.size(), 1000, 1651, tracks) && tracks.size() == 1;
        const Track& track = tracks[7];
        ok = ok && track.chunks.size() == 1 && track.chunks[0].offset == 1050 && track.chunks[0].samples == 2 && track.samples[1].size == 301 && track.samples[0].key &&
            !track.samples[1].key && track.samples[1].shift == -5 && DurationOf(track) == 2000;

        // Samples past the data, a cut moof, and a count larger than the box are refused, and change nothing.
        ok = ok && !ReadFragment(moof.data(), moof.size(), 1000, 1650, tracks) && !ReadFragment(moof.data(), moof.size() - 1, 1000, 1651, tracks) && tracks[7].samples.size() == 2;
        Bytes many = moof;
        many[8 + 8 + 24 + 8 + 4] = 0x7F;
        ok = ok && !ReadFragment(many.data(), many.size(), 1000, 1651, tracks) && tracks[7].samples.size() == 2;

        // Not a fragmented file's moov, and not one at all.
        Bytes plain;
        AppendBox(plain, Type("moov"), [&] { AppendBox(plain, Type("mvhd"), [&] { plain.resize(plain.size() + 100, 1); }); });
        ok = ok && MakeMovie(plain.data(), plain.size(), tracks).empty() && MakeMovie(moof.data(), moof.size(), tracks).empty();
        ok = ok && Rescale(90'000'000'000ULL, 30000, 48000) == 144'000'000'000ULL;
        std::printf(ok ? "Fragments: ok\n" : "FAIL: the fragments\n");
        return ok;
    }

    // Four seconds of video with the tone, with a copy taken after three: the copy, cut and spoiled as a power cut may
    // leave it, is finished into an ordinary file that plays, and finishing it again changes nothing.
    bool FinishAfterACut(int32_t codec, const char* name)
    {
        std::wstring path = TempPath(L"vv_encode_test_cut.mp4");
        std::wstring left = TempPath(L"vv_encode_test_left.mp4");
        ToneTap tap;
        LARGE_INTEGER frequency;
        LARGE_INTEGER now;
        QueryPerformanceFrequency(&frequency);
        QueryPerformanceCounter(&now);
        tap.frequency = frequency.QuadPart;
        tap.anchor = now.QuadPart - (frequency.QuadPart / 2);
        vv_encode_config config = { path.c_str(), Width, Height, Fps, 6'000'000, codec, 160'000, &ToneTap::Read, &tap };
        vv_encoder* encoder = nullptr;
        if (vv_encode_open(&config, &encoder) != VV_ENCODE_OK)
        {
            std::printf("FAIL %s: did not open for the cut\n", name);
            return false;
        }

        std::vector<uint8_t> frame(static_cast<size_t>(Width) * Height * 4);
        vv::mp4::Bytes cut;
        for (int i = 0; i < Fps * 4; i++)
        {
            for (size_t k = 0; k < frame.size(); k += 4)
            {
                frame[k] = static_cast<uint8_t>((k / 4) + (static_cast<size_t>(i) * 4));
                frame[k + 1] = static_cast<uint8_t>((k / 4 / Width) + static_cast<size_t>(i));
            }

            QueryPerformanceCounter(&now);
            vv_encode_push_video(encoder, frame.data(), static_cast<int32_t>(frame.size()), now.QuadPart);
            std::this_thread::sleep_for(std::chrono::milliseconds(1000 / Fps));
            if (i == Fps * 3)
            {
                cut = ReadAll(path);
            }
        }

        bool ok = vv_encode_close(encoder) == VV_ENCODE_OK && IsOrdinary(ReadAll(path));
        int64_t end = 0;
        int whole = ReadVideo(path, end);
        ok = ok && whole > 0 && !IsOrdinary(cut);
        int64_t duration = 0;

        // As it was, with a torn last fragment, with zeros where data had not reached the disk, and with an index cut
        // while it was being added.
        vv::mp4::Bytes torn(cut.begin(), cut.end() - 1000);
        vv::mp4::Bytes zeros = cut;
        zeros.resize(zeros.size() + 5000, 0);
        vv::mp4::Bytes indexed = cut;
        vv::mp4::Append32(indexed, 4000);
        vv::mp4::Append32(indexed, vv::mp4::Type("moov"));
        for (const vv::mp4::Bytes& bytes : { cut, torn, zeros, indexed })
        {
            WriteAll(left, bytes);
            int32_t finished = vv_encode_finish_file(left.c_str(), &duration);
            vv::mp4::Bytes result = ReadAll(left);
            GUID subtype = {};
            int64_t first = -1;
            int64_t audioEnd = 0;
            int frames = ReadVideo(left, end);
            bool audio = ReadAudio(left, subtype, first, audioEnd);
            bool good = finished == VV_ENCODE_OK && IsOrdinary(result) && frames > 0 && frames < whole && end > 15'000'000 && audio && first < 300'000 &&
                std::llabs(audioEnd - end) < 5'000'000 && std::llabs((duration * 10'000) - std::max(end, audioEnd)) < 500'000;
            good = good && vv_encode_finish_file(left.c_str(), &duration) == VV_ENCODE_NOT_FRAGMENTED && ReadAll(left) == result;
            std::printf("%s cut of %zu bytes: %d of %d frames, video to %.2f s, audio to %.2f s%s\n", name, bytes.size(), frames, whole, end / 1e7, audioEnd / 1e7, good ? "" : "  FAIL");
            ok = ok && good;
        }

        // Cut before anything can be played, and not an MP4.
        WriteAll(left, vv::mp4::Bytes(cut.begin(), cut.begin() + 1500));
        ok = ok && vv_encode_finish_file(left.c_str(), &duration) == VV_ENCODE_EMPTY;
        WriteAll(left, {});
        ok = ok && vv_encode_finish_file(left.c_str(), &duration) == VV_ENCODE_EMPTY;
        DeleteFileW(left.c_str());
        ok = ok && vv_encode_finish_file(left.c_str(), &duration) == VV_ENCODE_SYSTEM_ERROR && vv_encode_finish_file(nullptr, &duration) == VV_ENCODE_INVALID_ARGUMENT;
        DeleteFileW(path.c_str());
        std::printf(ok ? "%s after a cut: ok\n" : "FAIL %s: after a cut\n", name);
        return ok;
    }

    // Three seconds of video with the tone: the file has an AAC track that starts with the video and lasts as long.
    bool EncodeWithAudio()
    {
        std::wstring path = TempPath(L"vv_encode_test_audio.mp4");
        DeleteFileW(path.c_str());
        LARGE_INTEGER frequency;
        LARGE_INTEGER now;
        QueryPerformanceFrequency(&frequency);
        QueryPerformanceCounter(&now);
        ToneTap tap;
        tap.frequency = frequency.QuadPart;
        tap.anchor = now.QuadPart - (frequency.QuadPart / 2);

        vv_encode_config config = { path.c_str(), Width, Height, Fps, 6'000'000, VV_ENCODE_CODEC_H264, 160'000, &ToneTap::Read, &tap };
        vv_encoder* encoder = nullptr;
        if (vv_encode_open(&config, &encoder) != VV_ENCODE_OK)
        {
            std::printf("FAIL audio: open\n");
            return false;
        }

        const int frames = 90;
        std::vector<uint8_t> frame(static_cast<size_t>(Width) * Height * 4, 128);
        auto start = std::chrono::steady_clock::now();
        for (int i = 0; i < frames; i++)
        {
            QueryPerformanceCounter(&now);
            vv_encode_push_video(encoder, frame.data(), static_cast<int32_t>(frame.size()), now.QuadPart);
            std::this_thread::sleep_until(start + std::chrono::microseconds((static_cast<int64_t>(i) + 1) * 1'000'000 / Fps));
        }

        vv_encode_stats stats = {};
        vv_encode_get_stats(encoder, &stats);
        int32_t closed = vv_encode_close(encoder);

        GUID subtype = {};
        int64_t first = 0;
        int64_t end = 0;
        bool read = ReadAudio(path, subtype, first, end);
        std::printf("audio: frames %lld, offset %lld us, first %.3f s, end %.3f s\n", static_cast<long long>(stats.audio_frames),
            static_cast<long long>(stats.av_offset_us), first / 1e7, end / 1e7);
        DeleteFileW(path.c_str());
        bool ok = closed == VV_ENCODE_OK && read && subtype == MFAudioFormat_AAC && first < 300'000 && std::llabs(end - 30'000'000) < 1'500'000 &&
            stats.audio_frames > vv::encode::AudioRate * 2;
        if (!ok)
        {
            std::printf("FAIL audio: the AAC track does not start with the video or last as long\n");
        }

        return ok;
    }

    // Video times on another base than the bus (as Unity's Stopwatch was, an hour off): the audio never
    // lines up, and the video must still be written at full rate, with silence keeping the audio near it.
    bool AudioOnAnotherClock(int64_t offsetSeconds)
    {
        std::wstring path = TempPath(L"vv_encode_test_clock.mp4");
        DeleteFileW(path.c_str());
        LARGE_INTEGER frequency;
        LARGE_INTEGER now;
        QueryPerformanceFrequency(&frequency);
        QueryPerformanceCounter(&now);
        ToneTap tap;
        tap.frequency = frequency.QuadPart;
        tap.anchor = now.QuadPart - (frequency.QuadPart / 2);
        const int64_t offset = offsetSeconds * frequency.QuadPart;

        vv_encode_config config = { path.c_str(), Width, Height, Fps, 6'000'000, VV_ENCODE_CODEC_H264, 160'000, &ToneTap::Read, &tap };
        vv_encoder* encoder = nullptr;
        if (vv_encode_open(&config, &encoder) != VV_ENCODE_OK)
        {
            std::printf("FAIL another clock: open\n");
            return false;
        }

        const int frames = 90;
        std::vector<uint8_t> frame(static_cast<size_t>(Width) * Height * 4, 128);
        auto start = std::chrono::steady_clock::now();
        for (int i = 0; i < frames; i++)
        {
            QueryPerformanceCounter(&now);
            vv_encode_push_video(encoder, frame.data(), static_cast<int32_t>(frame.size()), now.QuadPart + offset);
            std::this_thread::sleep_until(start + std::chrono::microseconds((static_cast<int64_t>(i) + 1) * 1'000'000 / Fps));
        }

        vv_encode_stats stats = {};
        vv_encode_get_stats(encoder, &stats);
        int32_t closed = vv_encode_close(encoder);
        std::printf("another clock (%+lld s): written %lld, dropped %lld, audio %lld, silence %lld\n", static_cast<long long>(offsetSeconds),
            static_cast<long long>(stats.written), static_cast<long long>(stats.dropped), static_cast<long long>(stats.audio_frames), static_cast<long long>(stats.audio_silence_frames));
        DeleteFileW(path.c_str());
        bool ok = closed == VV_ENCODE_OK && stats.dropped == 0 && stats.audio_frames <= vv::encode::AudioRate * 3 && stats.audio_frames >= vv::encode::AudioRate;
        if (!ok)
        {
            std::printf("FAIL: a bus on another clock held the video back or filled too much\n");
        }

        return ok;
    }

    bool AudioTiming()
    {
        vv::encode::Placement gap = vv::encode::Place(1000, 480, 0);
        vv::encode::Placement overlap = vv::encode::Place(-100, 480, 0);
        vv::encode::Placement before = vv::encode::Place(-1000, 480, 0);
        vv::encode::Placement follows = vv::encode::Place(30, 480, 0);
        bool ok = vv::encode::FrameAt(10'000'000, 0, 10'000'000) == 48000 && vv::encode::FrameAt(0, 10'000'000, 10'000'000) == -48000 &&
            vv::encode::FrameAt(104, 0, 10'000'000) == 0 && vv::encode::FrameAt(105, 0, 10'000'000) == 1 &&
            gap.silence == 1000 && gap.skip == 0 && overlap.skip == 100 && before.skip == 480 && follows.silence == 0 && follows.skip == 0 &&
            vv::encode::FileTimeToFrames(10'000'000) == 48000 && vv::encode::FramesToFileTime(48000) == 10'000'000 &&
            vv::encode::TicksToFileTime(10'000'000LL * 3600 * 24, 10'000'000) == 864'000'000'000LL && vv::encode::AacBytesPerSecond(160'000) == 20000 &&
            vv::encode::AacBytesPerSecond(150'000) == 20000 && vv::encode::AacBytesPerSecond(64'000) == 12000;
        float in[] = { 0.0f, 1.0f, -1.0f, 2.0f, -2.0f };
        int16_t out[5];
        vv::encode::ToPcm16(in, out, 5);
        ok = ok && out[0] == 0 && out[1] == 32767 && out[2] == -32767 && out[3] == 32767 && out[4] == -32768;
        if (!ok)
        {
            std::printf("FAIL: audio timing helpers\n");
        }

        return ok;
    }

    bool EncodeOne(int32_t codec, const wchar_t* name)
    {
        std::wstring path = TempPath(codec == VV_ENCODE_CODEC_AV1 ? L"vv_encode_test_av1.mp4" : L"vv_encode_test_h264.mp4");
        DeleteFileW(path.c_str());
        const int frames = 150;

        vv_encode_config config = { path.c_str(), Width, Height, Fps, 6'000'000, codec };
        vv_encoder* encoder = nullptr;
        int32_t opened = vv_encode_open(&config, &encoder);
        if (opened != VV_ENCODE_OK)
        {
            std::wprintf(L"FAIL %s: open returned %d\n", name, opened);
            return false;
        }

        std::vector<uint8_t> frame(static_cast<size_t>(Width) * Height * 4);
        auto start = std::chrono::steady_clock::now();
        for (int i = 0; i < frames; i++)
        {
            // A moving gradient, so the encoder has motion to code.
            for (int32_t y = 0; y < Height; y++)
            {
                uint8_t* row = frame.data() + (static_cast<size_t>(y) * Width * 4);
                for (int32_t x = 0; x < Width; x++)
                {
                    row[(x * 4) + 0] = static_cast<uint8_t>(x + (i * 4));
                    row[(x * 4) + 1] = static_cast<uint8_t>(y + (i * 2));
                    row[(x * 4) + 2] = static_cast<uint8_t>(i);
                    row[(x * 4) + 3] = 255;
                }
            }

            LARGE_INTEGER now;
            QueryPerformanceCounter(&now);
            vv_encode_push_video(encoder, frame.data(), static_cast<int32_t>(frame.size()), now.QuadPart);
            std::this_thread::sleep_until(start + std::chrono::microseconds((static_cast<int64_t>(i) + 1) * 1'000'000 / Fps));
        }

        vv_encode_stats stats = {};
        vv_encode_get_stats(encoder, &stats);
        int32_t closed = vv_encode_close(encoder);
        WIN32_FILE_ATTRIBUTE_DATA file = {};
        bool exists = GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &file) != 0;
        long long bytes = exists ? (static_cast<long long>(file.nFileSizeHigh) << 32) | file.nFileSizeLow : 0;
        std::wprintf(L"%s: pushed %lld, written %lld, dropped %lld, write avg %lld us, max %lld us, hardware %d, error 0x%08x, file %lld bytes\n",
            name, static_cast<long long>(stats.pushed), static_cast<long long>(stats.written), static_cast<long long>(stats.dropped),
            stats.written > 0 ? static_cast<long long>(stats.total_write_us / stats.written) : 0LL, static_cast<long long>(stats.max_write_us),
            stats.hardware, static_cast<unsigned>(stats.last_error), bytes);

        if (closed != VV_ENCODE_OK || !exists || bytes == 0 || stats.written + stats.dropped != frames)
        {
            std::wprintf(L"FAIL %s: the file was not written\n", name);
            return false;
        }

        GUID subtype = {};
        UINT32 profile = 0;
        UINT32 matrix = 0;
        UINT32 range = 0;
        if (!ReadFormat(path, subtype, profile, matrix, range))
        {
            std::wprintf(L"FAIL %s: the file cannot be read back\n", name);
            return false;
        }

        const GUID expected = codec == VV_ENCODE_CODEC_AV1 ? MFVideoFormat_AV1 : MFVideoFormat_H264;
        std::wprintf(L"%s: profile %u, matrix %u, range %u\n", name, profile, matrix, range);
        bool ok = subtype == expected && (codec != VV_ENCODE_CODEC_H264 || profile == eAVEncH264VProfile_High) && matrix == MFVideoTransferMatrix_BT709 &&
            range == MFNominalRange_16_235;
        if (!ok)
        {
            std::wprintf(L"FAIL %s: the file's format is not the one asked for\n", name);
        }

        DeleteFileW(path.c_str());
        return ok;
    }
}

int main()
{
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    MFStartup(MF_VERSION);
    bool ok = vv_encode_api_version() == VV_ENCODE_API_VERSION;

    ok = AudioTiming() && ok;
    ok = Fragments() && ok;

    // H.264 always runs: without a hardware encoder the Sink Writer falls back to Microsoft's.
    ok = EncodeOne(VV_ENCODE_CODEC_H264, L"H.264") && ok;
    ok = EncodeWithAudio() && ok;
    ok = FinishAfterACut(VV_ENCODE_CODEC_H264, "H.264") && ok;
    ok = AudioOnAnotherClock(-3600) && ok;
    ok = AudioOnAnotherClock(3600) && ok;
    if (vv_encode_hardware_available(VV_ENCODE_CODEC_AV1))
    {
        ok = EncodeOne(VV_ENCODE_CODEC_AV1, L"AV1") && ok;
        ok = FinishAfterACut(VV_ENCODE_CODEC_AV1, "AV1") && ok;
    }
    else
    {
        std::printf("SKIP AV1: no hardware AV1 encoder on this system\n");
    }

    // Closed without a frame: no unplayable file is left.
    std::wstring empty = TempPath(L"vv_encode_test_empty.mp4");
    vv_encode_config config = { empty.c_str(), Width, Height, Fps, 6'000'000, VV_ENCODE_CODEC_H264 };
    vv_encoder* encoder = nullptr;
    if (vv_encode_open(&config, &encoder) == VV_ENCODE_OK)
    {
        vv_encode_close(encoder);
        if (GetFileAttributesW(empty.c_str()) != INVALID_FILE_ATTRIBUTES)
        {
            std::printf("FAIL: an empty recording left its file\n");
            DeleteFileW(empty.c_str());
            ok = false;
        }
    }

    vv_encode_config odd = { empty.c_str(), Width + 1, Height, Fps, 6'000'000, VV_ENCODE_CODEC_H264 };
    vv_encode_config unknown = { empty.c_str(), Width, Height, Fps, 6'000'000, 7 };
    if (vv_encode_open(&odd, &encoder) != VV_ENCODE_INVALID_ARGUMENT || vv_encode_open(&unknown, &encoder) != VV_ENCODE_INVALID_ARGUMENT ||
        vv_encode_hardware_available(7) != 0)
    {
        std::printf("FAIL: a bad configuration was accepted\n");
        ok = false;
    }

    // More than any level of H.264 allows, which only the encoder itself finds.
    vv_encode_config heavy = { empty.c_str(), Width, Height, Fps, 2'000'000'000, VV_ENCODE_CODEC_H264 };
    if (vv_encode_open(&heavy, &encoder) == VV_ENCODE_OK)
    {
        std::printf("A bitrate of 2 Gbit/s was accepted; opening without success is not tested.\n");
        vv_encode_close(encoder);
    }
    else if (GetFileAttributesW(empty.c_str()) != INVALID_FILE_ATTRIBUTES)
    {
        std::printf("FAIL: an encoder that did not open left its file\n");
        DeleteFileW(empty.c_str());
        ok = false;
    }

    MFShutdown();
    CoUninitialize();
    std::printf(ok ? "PASS\n" : "FAIL\n");
    return ok ? 0 : 1;
}
