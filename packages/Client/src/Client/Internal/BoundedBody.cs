// <copyright file="BoundedBody.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

namespace Atya.Http.Client;

/// <summary>
/// Reads a response body without ever holding more than the bound plus one buffer.
/// </summary>
internal static class BoundedBody
{
    private const int BufferSize = 8192;

    /// <summary>
    /// Reads the body, or returns <see langword="null"/> when it is larger than <paramref name="maxBytes"/>.
    /// </summary>
    /// <param name="content">The content to read.</param>
    /// <param name="maxBytes">The bound.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes, or <see langword="null"/> when too large.</returns>
    internal static async Task<byte[]?> ReadAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        var declared = content.Headers.ContentLength;
        if (declared is > 0 && declared > maxBytes)
        {
            return null;
        }

        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[BufferSize];
            long total = 0;
            int read;
            while ((read = await stream.ReadAsync(chunk.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
    }
}
