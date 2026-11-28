// <copyright file="TestSupport.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atya.Http.Client.UnitTests;

internal sealed class FuncHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;

    internal FuncHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    {
        _send = send;
    }

    internal static FuncHandler Returning(HttpResponseMessage response)
    {
        return new FuncHandler((_, _) => Task.FromResult(response));
    }

    internal static FuncHandler Throwing(Exception exception)
    {
        return new FuncHandler((_, _) => throw exception);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return _send(request, cancellationToken);
    }
}

/// <summary>
/// A body whose stream yields some bytes and then fails.
/// </summary>
internal sealed class FailingContent : HttpContent
{
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        throw new IOException("secret-socket-detail");
    }

    protected override Task<Stream> CreateContentReadStreamAsync()
    {
        return Task.FromResult<Stream>(new FailingStream());
    }

    protected override bool TryComputeLength(out long length)
    {
        length = -1;
        return false;
    }

    private sealed class FailingStream : Stream
    {
        private bool _first = true;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("secret-socket-detail");

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_first)
            {
                _first = false;
                buffer.Span[0] = (byte)'{';
                return ValueTask.FromResult(1);
            }

            throw new IOException("secret-socket-detail");
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>
/// An unbounded chunked-style body that counts how many bytes were pulled from it.
/// </summary>
internal sealed class EndlessContent : HttpContent
{
    private readonly EndlessStream _stream = new();

    internal long BytesServed => _stream.Served;

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new NotSupportedException();

    protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(_stream);

    protected override bool TryComputeLength(out long length)
    {
        length = -1;
        return false;
    }

    private sealed class EndlessStream : Stream
    {
        internal long Served { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            buffer.Span.Fill((byte)' ');
            Served += buffer.Length;
            return ValueTask.FromResult(buffer.Length);
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

internal static class Make
{
    internal static AtyaHttpClient Client(HttpMessageHandler handler, Action<AtyaHttpClientOptions>? configure = null, TimeSpan? timeout = null)
    {
        var options = new AtyaHttpClientOptions();
        configure?.Invoke(options);
        var http = new HttpClient(handler, disposeHandler: false);
        if (timeout is { } value)
        {
            http.Timeout = value;
        }

        return new AtyaHttpClient(http, Options.Create(options), NullLogger<AtyaHttpClient>.Instance);
    }

    internal static AtyaHttpClient Client(HttpResponseMessage response, Action<AtyaHttpClientOptions>? configure = null)
    {
        return Client(FuncHandler.Returning(response), configure);
    }

    internal static StringContent Json(string json, string mediaType = "application/json")
    {
        return new StringContent(json, Encoding.UTF8, mediaType);
    }

    internal static StringContent Problem(
        int status,
        string? title = null,
        string? detail = null,
        string? errorCode = null,
        object? errors = null)
    {
        var body = new Dictionary<string, object?> { ["status"] = status };
        if (title is not null)
        {
            body["title"] = title;
        }

        if (detail is not null)
        {
            body["detail"] = detail;
        }

        if (errorCode is not null)
        {
            body["errorCode"] = errorCode;
        }

        if (errors is not null)
        {
            body["errors"] = errors;
        }

        return Json(JsonSerializer.Serialize(body), "application/problem+json");
    }
}
