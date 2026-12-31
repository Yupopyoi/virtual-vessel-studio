// The index of a fragmented MP4 as Media Foundation's fragmented sink writes it, and the ordinary index made from it
// (recording detailed design 8.3). Pure: bytes in, tables and bytes out. The file is read and written in vv_mp4_file.cpp.
//
// A fragmented file is ftyp, a moov without samples, then pairs of moof (the samples of about a third of a second)
// and mdat (their data), so what was written before a crash can be played. An ordinary file has one moov with all of
// them, which every editor reads.

#ifndef VV_MP4_INDEX_H
#define VV_MP4_INDEX_H

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <map>
#include <vector>

namespace vv::mp4
{
    using Bytes = std::vector<uint8_t>;

    constexpr uint32_t Type(const char (&name)[5])
    {
        return (static_cast<uint32_t>(static_cast<uint8_t>(name[0])) << 24) | (static_cast<uint32_t>(static_cast<uint8_t>(name[1])) << 16) |
            (static_cast<uint32_t>(static_cast<uint8_t>(name[2])) << 8) | static_cast<uint32_t>(static_cast<uint8_t>(name[3]));
    }

    inline uint32_t Read32(const uint8_t* p)
    {
        return (static_cast<uint32_t>(p[0]) << 24) | (static_cast<uint32_t>(p[1]) << 16) | (static_cast<uint32_t>(p[2]) << 8) | p[3];
    }

    inline uint64_t Read64(const uint8_t* p)
    {
        return (static_cast<uint64_t>(Read32(p)) << 32) | Read32(p + 4);
    }

    inline void Append32(Bytes& out, uint32_t value)
    {
        for (int shift = 24; shift >= 0; shift -= 8)
        {
            out.push_back(static_cast<uint8_t>(value >> shift));
        }
    }

    inline void Append64(Bytes& out, uint64_t value)
    {
        Append32(out, static_cast<uint32_t>(value >> 32));
        Append32(out, static_cast<uint32_t>(value));
    }

    // A box inside a buffer; an invalid one has a type of 0.
    struct Box
    {
        uint32_t type = 0;
        const uint8_t* start = nullptr;
        size_t size = 0;
        const uint8_t* body = nullptr;
        size_t bodySize = 0;
    };

    // The box at the start of data. One whose size does not fit in it is invalid.
    inline Box BoxAt(const uint8_t* data, size_t length)
    {
        if (length < 8)
        {
            return {};
        }

        uint64_t size = Read32(data);
        size_t header = 8;
        if (size == 1 && length >= 16)
        {
            size = Read64(data + 8);
            header = 16;
        }

        if (size < header || size > length)
        {
            return {};
        }

        return { Read32(data + 4), data, static_cast<size_t>(size), data + header, static_cast<size_t>(size) - header };
    }

    inline std::vector<Box> Children(const uint8_t* data, size_t length)
    {
        std::vector<Box> boxes;
        for (size_t at = 0; at < length;)
        {
            Box box = BoxAt(data + at, length - at);
            if (box.type == 0)
            {
                break;
            }

            boxes.push_back(box);
            at += box.size;
        }

        return boxes;
    }

    inline Box Child(const Box& parent, uint32_t type)
    {
        for (const Box& box : Children(parent.body, parent.bodySize))
        {
            if (box.type == type)
            {
                return box;
            }
        }

        return {};
    }

    // Samples that follow each other in the file.
    struct Chunk
    {
        uint64_t offset = 0;
        uint32_t samples = 0;
    };

    struct Sample
    {
        uint32_t size = 0;
        uint32_t duration = 0;
        int32_t shift = 0;    // From the decoding time to the time it shows.
        bool key = true;
    };

    struct Track
    {
        std::vector<Sample> samples;
        std::vector<Chunk> chunks;
    };

    // By track id.
    using Tracks = std::map<uint32_t, Track>;

    // Reads one moof. False when it has a form this writer does not make, or its samples lie outside its mdat,
    // which is from dataStart up to dataEnd; tracks is then unchanged.
    inline bool ReadFragment(const uint8_t* moof, size_t length, uint64_t dataStart, uint64_t dataEnd, Tracks& tracks)
    {
        constexpr uint32_t SampleIsNotSync = 0x10000;
        Box fragment = BoxAt(moof, length);
        if (fragment.type != Type("moof"))
        {
            return false;
        }

        Tracks read;
        for (const Box& traf : Children(fragment.body, fragment.bodySize))
        {
            if (traf.type != Type("traf"))
            {
                continue;
            }

            Box header = Child(traf, Type("tfhd"));
            if (header.type == 0 || header.bodySize < 16 || (Read32(header.body) & 0xFFFFFF) != 1)
            {
                // Only an explicit base offset, as the sink writes it.
                return false;
            }

            Track& track = read[Read32(header.body + 4)];
            uint64_t base = Read64(header.body + 8);
            for (const Box& run : Children(traf.body, traf.bodySize))
            {
                if (run.type != Type("trun"))
                {
                    continue;
                }

                constexpr uint32_t AllFields = 0xF01;
                if (run.bodySize < 12 || (Read32(run.body) & 0xFFFFFF) != AllFields)
                {
                    return false;
                }

                uint32_t count = Read32(run.body + 4);
                if (count > (run.bodySize - 12) / 16)
                {
                    return false;
                }

                Chunk chunk = { base + static_cast<uint64_t>(static_cast<int64_t>(static_cast<int32_t>(Read32(run.body + 8)))), count };
                uint64_t end = chunk.offset;
                for (uint32_t i = 0; i < count; i++)
                {
                    const uint8_t* entry = run.body + 12 + (static_cast<size_t>(i) * 16);
                    Sample sample = { Read32(entry + 4), Read32(entry), static_cast<int32_t>(Read32(entry + 12)), (Read32(entry + 8) & SampleIsNotSync) == 0 };
                    end += sample.size;
                    track.samples.push_back(sample);
                }

                if (chunk.offset < dataStart || end > dataEnd)
                {
                    return false;
                }

                if (count > 0)
                {
                    track.chunks.push_back(chunk);
                }
            }
        }

        for (auto& [id, track] : read)
        {
            Track& target = tracks[id];
            target.samples.insert(target.samples.end(), track.samples.begin(), track.samples.end());
            target.chunks.insert(target.chunks.end(), track.chunks.begin(), track.chunks.end());
        }

        return true;
    }

    // Writes a box around what body appends.
    template <typename Body>
    void AppendBox(Bytes& out, uint32_t type, Body body)
    {
        size_t start = out.size();
        Append32(out, 0);
        Append32(out, type);
        body();
        uint32_t size = static_cast<uint32_t>(out.size() - start);
        for (int i = 0; i < 4; i++)
        {
            out[start + static_cast<size_t>(i)] = static_cast<uint8_t>(size >> (24 - (8 * i)));
        }
    }

    inline void AppendCopy(Bytes& out, const Box& box)
    {
        out.insert(out.end(), box.start, box.start + box.size);
    }

    // Runs of equal values as (count, value), as stts and ctts hold them.
    template <typename Value>
    std::vector<std::pair<uint32_t, uint32_t>> Runs(const std::vector<Sample>& samples, Value value)
    {
        std::vector<std::pair<uint32_t, uint32_t>> runs;
        for (const Sample& sample : samples)
        {
            uint32_t current = value(sample);
            if (runs.empty() || runs.back().second != current)
            {
                runs.emplace_back(0, current);
            }

            runs.back().first++;
        }

        return runs;
    }

    inline void AppendRuns(Bytes& out, uint32_t type, uint32_t version, const std::vector<std::pair<uint32_t, uint32_t>>& runs)
    {
        AppendBox(out, type, [&] {
            Append32(out, version << 24);
            Append32(out, static_cast<uint32_t>(runs.size()));
            for (const auto& [count, value] : runs)
            {
                Append32(out, count);
                Append32(out, value);
            }
        });
    }

    // The sample table: the format as it was, and where, how long, and how large every sample is.
    inline void AppendSampleTable(Bytes& out, const Box& original, const Track& track)
    {
        AppendBox(out, Type("stbl"), [&] {
            AppendCopy(out, Child(original, Type("stsd")));
            AppendRuns(out, Type("stts"), 0, Runs(track.samples, [](const Sample& s) { return s.duration; }));
            if (std::any_of(track.samples.begin(), track.samples.end(), [](const Sample& s) { return s.shift != 0; }))
            {
                AppendRuns(out, Type("ctts"), 1, Runs(track.samples, [](const Sample& s) { return static_cast<uint32_t>(s.shift); }));
            }

            AppendBox(out, Type("stsc"), [&] {
                std::vector<std::pair<uint32_t, uint32_t>> changes;
                for (size_t i = 0; i < track.chunks.size(); i++)
                {
                    if (changes.empty() || changes.back().second != track.chunks[i].samples)
                    {
                        changes.emplace_back(static_cast<uint32_t>(i + 1), track.chunks[i].samples);
                    }
                }

                Append32(out, 0);
                Append32(out, static_cast<uint32_t>(changes.size()));
                for (const auto& [first, samples] : changes)
                {
                    Append32(out, first);
                    Append32(out, samples);
                    Append32(out, 1);
                }
            });
            AppendBox(out, Type("stsz"), [&] {
                Append32(out, 0);
                Append32(out, 0);
                Append32(out, static_cast<uint32_t>(track.samples.size()));
                for (const Sample& sample : track.samples)
                {
                    Append32(out, sample.size);
                }
            });
            AppendBox(out, Type("co64"), [&] {
                Append32(out, 0);
                Append32(out, static_cast<uint32_t>(track.chunks.size()));
                for (const Chunk& chunk : track.chunks)
                {
                    Append64(out, chunk.offset);
                }
            });

            // Without it every sample is one a player can start at.
            if (std::any_of(track.samples.begin(), track.samples.end(), [](const Sample& s) { return !s.key; }))
            {
                AppendBox(out, Type("stss"), [&] {
                    Append32(out, 0);
                    size_t count = out.size();
                    Append32(out, 0);
                    uint32_t keys = 0;
                    for (size_t i = 0; i < track.samples.size(); i++)
                    {
                        if (track.samples[i].key)
                        {
                            Append32(out, static_cast<uint32_t>(i + 1));
                            keys++;
                        }
                    }

                    for (int i = 0; i < 4; i++)
                    {
                        out[count + static_cast<size_t>(i)] = static_cast<uint8_t>(keys >> (24 - (8 * i)));
                    }
                });
            }
        });
    }

    // Copies a header box (mvhd, tkhd, mdhd) with its duration set; offsets are those of its version 0 and 1.
    inline void AppendWithDuration(Bytes& out, const Box& box, size_t offset0, size_t offset1, uint64_t duration)
    {
        size_t start = out.size();
        AppendCopy(out, box);
        uint8_t* body = out.data() + start + (box.body - box.start);
        bool wide = box.bodySize > 0 && box.body[0] == 1;
        size_t offset = wide ? offset1 : offset0;
        size_t bytes = wide ? 8 : 4;
        if (box.bodySize < offset + bytes)
        {
            return;
        }

        // The narrow form's largest value stands for a duration it cannot hold.
        uint64_t value = wide ? duration : std::min<uint64_t>(duration, UINT32_MAX);
        for (size_t i = 0; i < bytes; i++)
        {
            body[offset + i] = static_cast<uint8_t>(value >> (8 * (bytes - 1 - i)));
        }
    }

    // The time scale of an mvhd or mdhd box; 0 when it is broken.
    inline uint32_t TimeScale(const Box& box)
    {
        size_t offset = box.bodySize > 0 && box.body[0] == 1 ? 20 : 12;
        return box.bodySize < offset + 4 ? 0 : Read32(box.body + offset);
    }

    // The track id in a tkhd box; 0, which no track has, when it is broken.
    inline uint32_t TrackId(const Box& box)
    {
        size_t offset = box.bodySize > 0 && box.body[0] == 1 ? 20 : 12;
        return box.bodySize < offset + 4 ? 0 : Read32(box.body + offset);
    }

    inline uint64_t DurationOf(const Track& track)
    {
        uint64_t total = 0;
        for (const Sample& sample : track.samples)
        {
            total += sample.duration;
        }

        return total;
    }

    inline uint64_t Rescale(uint64_t value, uint32_t from, uint32_t to)
    {
        return from == 0 ? 0 : ((value / from) * to) + (((value % from) * to) / from);
    }

    // The ordinary moov for a fragmented file's moov and the samples of its fragments; empty when the moov is not one of
    // a fragmented file. A track without samples is left out.
    inline Bytes MakeMovie(const uint8_t* moov, size_t length, const Tracks& tracks)
    {
        Bytes out;
        Box movie = BoxAt(moov, length);
        Box header = Child(movie, Type("mvhd"));
        uint32_t movieScale = TimeScale(header);
        if (movie.type != Type("moov") || Child(movie, Type("mvex")).type == 0 || movieScale == 0)
        {
            return out;
        }

        struct Entry
        {
            Box trak;
            Box mdia;
            const Track* track;
            uint64_t duration;
            uint64_t movieDuration;
        };
        std::vector<Entry> entries;
        uint64_t longest = 0;
        for (const Box& trak : Children(movie.body, movie.bodySize))
        {
            auto found = trak.type == Type("trak") ? tracks.find(TrackId(Child(trak, Type("tkhd")))) : tracks.end();
            Box mdia = Child(trak, Type("mdia"));
            uint32_t scale = TimeScale(Child(mdia, Type("mdhd")));
            if (found == tracks.end() || found->second.samples.empty() || scale == 0)
            {
                continue;
            }

            uint64_t duration = DurationOf(found->second);
            entries.push_back({ trak, mdia, &found->second, duration, Rescale(duration, scale, movieScale) });
            longest = std::max(longest, entries.back().movieDuration);
        }

        if (entries.empty())
        {
            return out;
        }

        AppendBox(out, Type("moov"), [&] {
            AppendWithDuration(out, header, 16, 24, longest);
            for (const Entry& entry : entries)
            {
                AppendBox(out, Type("trak"), [&] {
                    for (const Box& part : Children(entry.trak.body, entry.trak.bodySize))
                    {
                        if (part.type == Type("tkhd"))
                        {
                            AppendWithDuration(out, part, 20, 28, entry.movieDuration);
                        }
                        else if (part.type != Type("mdia"))
                        {
                            AppendCopy(out, part);
                        }
                    }

                    AppendBox(out, Type("mdia"), [&] {
                        for (const Box& part : Children(entry.mdia.body, entry.mdia.bodySize))
                        {
                            if (part.type == Type("mdhd"))
                            {
                                AppendWithDuration(out, part, 16, 24, entry.duration);
                            }
                            else if (part.type != Type("minf"))
                            {
                                AppendCopy(out, part);
                            }
                            else
                            {
                                AppendBox(out, Type("minf"), [&] {
                                    for (const Box& inner : Children(part.body, part.bodySize))
                                    {
                                        if (inner.type == Type("stbl"))
                                        {
                                            AppendSampleTable(out, inner, *entry.track);
                                        }
                                        else
                                        {
                                            AppendCopy(out, inner);
                                        }
                                    }
                                });
                            }
                        }
                    });
                });
            }
        });
        return out;
    }

    // The header of an mdat that covers size bytes, itself included. Written over the fragmented file's moov, it hides
    // that and every moof, which leaves the samples where they are and the new moov after them as the only index.
    inline Bytes MakeDataHeader(uint64_t size)
    {
        Bytes out;
        Append32(out, 1);
        Append32(out, Type("mdat"));
        Append64(out, size);
        return out;
    }
}

#endif
