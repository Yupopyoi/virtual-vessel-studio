#include "vv_mp4_file.h"

#include <chrono>
#include <new>

namespace vv::mp4
{
    namespace
    {
        constexpr auto KeepInterval = std::chrono::seconds(2);

        // Larger than any index box a recording has before it is finished, so that a broken size does not ask for the memory.
        constexpr uint64_t MaxIndexBox = 16 * 1024 * 1024;

        bool ReadAt(HANDLE file, uint64_t offset, void* target, uint32_t length)
        {
            LARGE_INTEGER position;
            position.QuadPart = static_cast<LONGLONG>(offset);
            DWORD read = 0;
            return SetFilePointerEx(file, position, nullptr, FILE_BEGIN) && ReadFile(file, target, length, &read, nullptr) && read == length;
        }

        bool WriteAt(HANDLE file, uint64_t offset, const Bytes& bytes)
        {
            LARGE_INTEGER position;
            position.QuadPart = static_cast<LONGLONG>(offset);
            DWORD written = 0;
            return SetFilePointerEx(file, position, nullptr, FILE_BEGIN) && WriteFile(file, bytes.data(), static_cast<DWORD>(bytes.size()), &written, nullptr) &&
                written == bytes.size();
        }

        bool EndAt(HANDLE file, uint64_t end)
        {
            LARGE_INTEGER position;
            position.QuadPart = static_cast<LONGLONG>(end);
            return SetFilePointerEx(file, position, nullptr, FILE_BEGIN) && SetEndOfFile(file);
        }

        uint64_t SizeOf(HANDLE file)
        {
            LARGE_INTEGER size;
            return GetFileSizeEx(file, &size) ? static_cast<uint64_t>(size.QuadPart) : 0;
        }

        // A box's header in the file; a type of 0 when it is not all there.
        struct Header
        {
            uint32_t type = 0;
            uint64_t size = 0;
            uint32_t length = 8;
        };

        Header HeaderAt(HANDLE file, uint64_t at, uint64_t fileSize)
        {
            uint8_t bytes[16];
            if (at + 8 > fileSize || !ReadAt(file, at, bytes, 8))
            {
                return {};
            }

            Header header = { Read32(bytes + 4), Read32(bytes), 8 };
            if (header.size == 1)
            {
                if (at + 16 > fileSize || !ReadAt(file, at, bytes, 16))
                {
                    return {};
                }

                header.size = Read64(bytes + 8);
                header.length = 16;
            }

            bool fits = header.size >= header.length && header.size <= fileSize - at;
            return fits ? header : Header{};
        }

        bool ReadBox(HANDLE file, uint64_t at, uint64_t size, Bytes& target)
        {
            if (size > MaxIndexBox)
            {
                return false;
            }

            target.resize(static_cast<size_t>(size));
            return ReadAt(file, at, target.data(), static_cast<uint32_t>(size));
        }
    }

    bool FragmentReader::ReadHead(HANDLE file, uint64_t size)
    {
        for (uint64_t at = 0;;)
        {
            Header header = HeaderAt(file, at, size);
            if (header.type == 0)
            {
                // Not written yet.
                return false;
            }

            if (header.type == Type("mdat") || header.type == Type("moof"))
            {
                // Its data comes before its index: an ordinary file.
                return true;
            }

            if (header.type == Type("moov"))
            {
                if (!ReadBox(file, at, header.size, _movie))
                {
                    return false;
                }

                _movieAt = at;
                _end = at + header.size;
                Box movie = BoxAt(_movie.data(), _movie.size());
                _fragmented = Child(movie, Type("mvex")).type != 0;
                return true;
            }

            at += header.size;
        }
    }

    void FragmentReader::Advance(HANDLE file, bool closed)
    {
        uint64_t size = SizeOf(file);
        _headRead = _headRead || ReadHead(file, size);
        if (!_fragmented)
        {
            return;
        }

        Bytes moof;
        for (;;)
        {
            Header index = HeaderAt(file, _end, size);
            Header data = index.type == Type("moof") ? HeaderAt(file, _end + index.size, size) : Header{};
            if (data.type != Type("mdat"))
            {
                return;
            }

            uint64_t dataAt = _end + index.size;
            uint64_t end = dataAt + data.size;
            if (!closed && HeaderAt(file, end, size).type != Type("moof"))
            {
                return;
            }

            if (!ReadBox(file, _end, index.size, moof) || !ReadFragment(moof.data(), moof.size(), dataAt + data.length, end, _tracks))
            {
                return;
            }

            _end = end;
        }
    }

    FinishResult FragmentReader::Finish(HANDLE file)
    {
        if (!_fragmented)
        {
            return _headRead ? FinishResult::NotFragmented : FinishResult::Empty;
        }

        Bytes movie = MakeMovie(_movie.data(), _movie.size(), _tracks);
        if (movie.empty())
        {
            return FinishResult::Empty;
        }

        // The new index first, over whatever follows the last whole fragment, and on the disk before the header that
        // switches to it. Until that single write inside the file's first sector, the file is still the fragmented one.
        if (!WriteAt(file, _end, movie) || !EndAt(file, _end + movie.size()) || !FlushFileBuffers(file))
        {
            EndAt(file, _end);
            return FinishResult::Failed;
        }

        if (!WriteAt(file, _movieAt, MakeDataHeader(_end - _movieAt)))
        {
            return FinishResult::Failed;
        }

        FlushFileBuffers(file);
        return FinishResult::Finished;
    }

    int64_t FragmentReader::DurationMs() const
    {
        Box movie = BoxAt(_movie.data(), _movie.size());
        uint64_t longest = 0;
        for (const Box& trak : Children(movie.body, movie.bodySize))
        {
            uint32_t scale = TimeScale(Child(Child(trak, Type("mdia")), Type("mdhd")));
            auto track = _tracks.find(TrackId(Child(trak, Type("tkhd"))));
            if (track != _tracks.end())
            {
                longest = std::max(longest, Rescale(DurationOf(track->second), scale, 1000));
            }
        }

        return static_cast<int64_t>(longest);
    }

    FileKeeper::~FileKeeper()
    {
        Stop();
        if (_file != INVALID_HANDLE_VALUE)
        {
            CloseHandle(_file);
        }
    }

    bool FileKeeper::Start(const std::wstring& path)
    {
        _file = CreateFileW(path.c_str(), GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (_file == INVALID_HANDLE_VALUE)
        {
            return false;
        }

        _thread = std::thread([this] { Run(); });
        return true;
    }

    void FileKeeper::Stop()
    {
        {
            std::lock_guard<std::mutex> lock(_mutex);
            _stopping = true;
        }

        _wake.notify_all();
        if (_thread.joinable())
        {
            _thread.join();
        }
    }

    FinishResult FileKeeper::Finish()
    {
        Stop();
        if (_file == INVALID_HANDLE_VALUE)
        {
            return FinishResult::Failed;
        }

        try
        {
            _reader.Advance(_file, true);
            return _reader.Finish(_file);
        }
        catch (const std::bad_alloc&)
        {
            return FinishResult::Failed;
        }
    }

    void FileKeeper::Run()
    {
        std::unique_lock<std::mutex> lock(_mutex);
        while (!_wake.wait_for(lock, KeepInterval, [this] { return _stopping; }))
        {
            lock.unlock();
            FlushFileBuffers(_file);
            try
            {
                _reader.Advance(_file, false);
            }
            catch (const std::bad_alloc&)
            {
                // The rest is read at the end, if there is memory then.
            }

            lock.lock();
        }
    }

    FinishResult FinishFile(const std::wstring& path, int64_t& durationMs)
    {
        durationMs = 0;
        HANDLE file = CreateFileW(path.c_str(), GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file == INVALID_HANDLE_VALUE)
        {
            return FinishResult::Failed;
        }

        FinishResult result = FinishResult::Failed;
        try
        {
            FragmentReader reader;
            reader.Advance(file, true);
            result = reader.Finish(file);
            durationMs = reader.DurationMs();
        }
        catch (const std::bad_alloc&)
        {
        }

        CloseHandle(file);
        return result;
    }
}
