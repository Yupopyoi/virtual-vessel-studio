using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace VirtualVessel.Application.Updates
{
    /// <summary>Where releases are read and downloaded from.</summary>
    public interface IUpdateSource
    {
        /// <summary>A small file or reply, at most <paramref name="maxBytes"/>.</summary>
        /// <exception cref="UpdateSourceException">It could not be read.</exception>
        Task<byte[]> ReadAsync(string url, int maxBytes, CancellationToken cancellationToken);

        /// <summary>Writes a file of <paramref name="size"/> bytes, and stops if more come.</summary>
        /// <exception cref="UpdateSourceException">It could not be read whole.</exception>
        Task DownloadAsync(string url, string path, long size, IProgress<long> received, CancellationToken cancellationToken);
    }

    /// <summary>The server could not be reached, refused, or sent something else than asked for.</summary>
    public sealed class UpdateSourceException : Exception
    {
        public UpdateSourceException(string message, Exception innerException = null)
            : base(message, innerException)
        {
        }
    }

    /// <summary>GitHub over HTTPS. Nothing about the user or their use of the application is sent.</summary>
    public sealed class HttpUpdateSource : IUpdateSource, IDisposable
    {
        private const int BufferSize = 1 << 18;
        private static readonly TimeSpan s_stall = TimeSpan.FromSeconds(30);

        private readonly HttpClient _client;

        public HttpUpdateSource()
        {
            // No overall timeout, as the package is large; a connection that stops sending is caught by the stall.
            _client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

            // GitHub asks for a user agent. The same for everyone, without the version.
            _client.DefaultRequestHeaders.UserAgent.ParseAdd("VirtualVesselStudio");
        }

        public async Task<byte[]> ReadAsync(string url, int maxBytes, CancellationToken cancellationToken)
        {
            using var bytes = new MemoryStream();
            await CopyAsync(url, bytes, maxBytes, null, cancellationToken).ConfigureAwait(false);
            return bytes.ToArray();
        }

        public async Task DownloadAsync(string url, string path, long size, IProgress<long> received, CancellationToken cancellationToken)
        {
            long length;
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
            {
                length = await CopyAsync(url, file, size, received, cancellationToken).ConfigureAwait(false);
            }

            if (length != size)
            {
                throw new UpdateSourceException($"{url} ended after {length} of {size} bytes.");
            }
        }

        public void Dispose()
        {
            _client.Dispose();
        }

        private async Task<long> CopyAsync(string url, Stream into, long most, IProgress<long> received, CancellationToken cancellationToken)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stall.CancelAfter(s_stall);
            try
            {
                using HttpResponseMessage response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
                stall.CancelAfter(Timeout.InfiniteTimeSpan);
                if (!response.IsSuccessStatusCode)
                {
                    throw new UpdateSourceException($"{url} answered {(int)response.StatusCode}.");
                }

                using Stream body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);

                // Unity's runtime does not stop a read for a canceled token; closing the response does.
                using CancellationTokenRegistration close = cancellationToken.Register(response.Dispose);
                var buffer = new byte[BufferSize];
                long total = 0;
                int read;
                while ((read = await ReadOrStallAsync(body, buffer, response).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > most)
                    {
                        throw new UpdateSourceException($"{url} sent more than {most} bytes.");
                    }

                    // Into memory or a local file: a full disk goes up as it is.
                    await WriteAsync(into, buffer, read).ConfigureAwait(false);
                    received?.Report(total);
                }

                cancellationToken.ThrowIfCancellationRequested();
                return total;
            }
            catch (Exception exception) when (cancellationToken.IsCancellationRequested)
            {
                // An aborted read shows as another exception in Unity's runtime.
                throw new OperationCanceledException("The download was canceled.", exception, cancellationToken);
            }
            catch (Exception exception) when (!(exception is DiskWriteException) && IsConnectionFailure(exception))
            {
                throw new UpdateSourceException($"{url} could not be read: {exception.Message}", exception);
            }
            catch (DiskWriteException exception)
            {
                throw exception.InnerException;
            }
        }

        private static async Task WriteAsync(Stream into, byte[] buffer, int count)
        {
            try
            {
                await into.WriteAsync(buffer, 0, count).ConfigureAwait(false);
            }
            catch (IOException exception)
            {
                throw new DiskWriteException(exception);
            }
        }

        private static async Task<int> ReadOrStallAsync(Stream body, byte[] buffer, HttpResponseMessage response)
        {
            Task<int> read = body.ReadAsync(buffer, 0, buffer.Length);
            using var timer = new CancellationTokenSource();
            if (await Task.WhenAny(read, Task.Delay(s_stall, timer.Token)).ConfigureAwait(false) == read)
            {
                timer.Cancel();
                return await read.ConfigureAwait(false);
            }

            response.Dispose();
            _ = read.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
            throw new UpdateSourceException($"No data came for {s_stall.TotalSeconds:0} seconds.");
        }

        private static bool IsConnectionFailure(Exception exception)
        {
            return exception is HttpRequestException || exception is IOException || exception is WebException
                || exception is OperationCanceledException || exception is ObjectDisposedException;
        }

        // Tells a failed write, which is this PC's, from a failed read, which is the connection's.
        private sealed class DiskWriteException : Exception
        {
            public DiskWriteException(IOException cause)
                : base(cause.Message, cause)
            {
            }
        }
    }
}
