// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Buffers;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Blake3;

#if BLAKE3_NATIVE
public partial struct Hasher
#else
public sealed partial class Hasher
#endif
{
    private const int StreamBufferSize = 64 * 1024;

    /// <summary>
    /// Calculates the BLAKE3 hash from the stream's current position to the end of the stream.
    /// </summary>
    /// <param name="stream">The readable stream to hash. The stream is left open.</param>
    /// <returns>The calculated 32-byte hash.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> does not support reading.</exception>
    /// <exception cref="IOException">An error occurred while reading the stream.</exception>
    public static Hash Hash(Stream stream)
    {
        ValidateStream(stream);

        using var hasher = New();
        var buffer = ArrayPool<byte>.Shared.Rent(StreamBufferSize);
        try
        {
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) != 0)
            {
                hasher.Update(buffer.AsSpan(0, read));
            }

            return hasher.Finalize();
        }
        finally
        {
            ReturnStreamBuffer(buffer);
        }
    }

    /// <summary>
    /// Asynchronously calculates the BLAKE3 hash from the stream's current position to the end of the stream.
    /// </summary>
    /// <param name="stream">The readable stream to hash. The stream is left open.</param>
    /// <returns>A value task that returns the calculated 32-byte hash.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> does not support reading.</exception>
    /// <exception cref="IOException">An error occurred while reading the stream.</exception>
    public static ValueTask<Hash> HashAsync(Stream stream) => HashAsync(stream, CancellationToken.None);

    /// <summary>
    /// Asynchronously calculates the BLAKE3 hash from the stream's current position to the end of the stream.
    /// </summary>
    /// <param name="stream">The readable stream to hash. The stream is left open.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A value task that returns the calculated 32-byte hash.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> does not support reading.</exception>
    /// <exception cref="IOException">An error occurred while reading the stream.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static ValueTask<Hash> HashAsync(Stream stream, CancellationToken cancellationToken)
    {
        ValidateStream(stream);
        return cancellationToken.IsCancellationRequested
            ? ValueTask.FromCanceled<Hash>(cancellationToken)
            : HashAsyncCore(stream, cancellationToken);
    }

    private static async ValueTask<Hash> HashAsyncCore(Stream stream, CancellationToken cancellationToken)
    {
        using var hasher = New();
        var buffer = ArrayPool<byte>.Shared.Rent(StreamBufferSize);
        try
        {
            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (read == 0)
                {
                    return hasher.Finalize();
                }

                hasher.Update(buffer.AsSpan(0, read));
            }
        }
        finally
        {
            ReturnStreamBuffer(buffer);
        }
    }

    private static void ValidateStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream must support reading.", nameof(stream));
        }
    }

    private static void ReturnStreamBuffer(byte[] buffer)
    {
        CryptographicOperations.ZeroMemory(buffer);
        ArrayPool<byte>.Shared.Return(buffer);
    }
}
