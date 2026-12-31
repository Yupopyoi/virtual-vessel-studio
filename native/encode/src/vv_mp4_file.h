// Keeps a fragmented MP4 safe while it is written, and makes it an ordinary one in place (recording detailed design 8.3).

#ifndef VV_MP4_FILE_H
#define VV_MP4_FILE_H

#include "vv_mp4_index.h"

#include <windows.h>

#include <condition_variable>
#include <cstdint>
#include <mutex>
#include <string>
#include <thread>

namespace vv::mp4
{
    enum class FinishResult
    {
        // An ordinary file now.
        Finished,

        // It was one already, or is not a fragmented MP4 of this encoder; unchanged.
        NotFragmented,

        // Ended before its first fragment: there is nothing to play.
        Empty,

        // Could not be read or written; what it had stays playable as a fragmented file.
        Failed,
    };

    // Reads the fragments of a file one after another, from where it stopped the last time.
    class FragmentReader
    {
    public:
        // Reads the complete fragments added since. While the file is still written (closed is false), the newest one is
        // left for later: its data may not all be there.
        void Advance(HANDLE file, bool closed);

        // Writes the ordinary index and hides the fragments' own. Call after Advance(file, true).
        FinishResult Finish(HANDLE file);

        // The time the samples read so far take, in milliseconds.
        int64_t DurationMs() const;

    private:
        bool ReadHead(HANDLE file, uint64_t size);

        bool _headRead = false;
        bool _fragmented = false;
        uint64_t _movieAt = 0;    // Where the file's own moov starts.
        uint64_t _end = 0;        // The end of the last fragment read.
        Bytes _movie;
        Tracks _tracks;
    };

    // While a file is recorded, writes it through to the disk every two seconds, so that a power cut takes no more than
    // that, and reads its fragments as they come, so that finishing hours of recording takes a moment. On a thread of its
    // own: a slow disk then holds up neither the encoder nor the caller.
    class FileKeeper
    {
    public:
        ~FileKeeper();

        // The file must exist and be shared for writing. False when it cannot be opened; recording goes on without.
        bool Start(const std::wstring& path);

        // Stops, without finishing the file.
        void Stop();

        // After the writer closed the file.
        FinishResult Finish();

    private:
        void Run();

        HANDLE _file = INVALID_HANDLE_VALUE;
        std::thread _thread;
        std::mutex _mutex;
        std::condition_variable _wake;
        bool _stopping = false;
        FragmentReader _reader;
    };

    // Finishes a file left by a crash or a power cut.
    FinishResult FinishFile(const std::wstring& path, int64_t& durationMs);
}

#endif
