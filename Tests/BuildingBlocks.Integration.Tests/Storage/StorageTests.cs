using System.Text;
using BuildingBlocks.Storage;
using BuildingBlocks.Storage.Exceptions;
using BuildingBlocks.Storage.Interfaces;
using BuildingBlocks.Storage.Services;
using BuildingBlocks.Storage.Utilities;
using BuildingBlocks.Testing.Integration.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Xunit;

namespace BuildingBlocks.Integration.Tests.Storage;

/// <summary>
/// Exercises every <see cref="IFileStorage"/> method on the real <see cref="S3FileStorage"/>,
/// against RustFS running in a container (needs Docker).
/// </summary>
public sealed class StorageTests(RustFsFixture fixture) : IClassFixture<RustFsFixture>, IDisposable
{
    private readonly S3FileStorage _s3 = fixture.CreateStorage();

    private IFileStorage Storage => _s3;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NewKey() => StorageKey.Create("tests", "storage");

    private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    private async Task<string> ReadAsync(string key)
    {
        await using var file = await Storage.GetAsync(key, Ct);
        Assert.NotNull(file);

        using var reader = new StreamReader(file.Content, Encoding.UTF8);

        return await reader.ReadToEndAsync(Ct);
    }

    public void Dispose() => _s3.Dispose();

    // PutAsync

    [Fact]
    public async Task Put_stores_the_bytes_and_describes_the_stored_file()
    {
        var key = NewKey();
        var text = "Zażółć gęślą jaźń";

        var stored = await Storage.PutAsync(key, Bytes(text), "text/plain", Ct);

        Assert.Equal(key, stored.Key);
        Assert.Equal(Encoding.UTF8.GetByteCount(text), stored.SizeBytes);
        Assert.Equal("text/plain", stored.ContentType);
        Assert.False(string.IsNullOrEmpty(stored.ETag));
    }

    [Fact]
    public async Task Put_replaces_an_existing_object()
    {
        var key = NewKey();

        await Storage.PutAsync(key, Bytes("first"), "text/plain", Ct);
        await Storage.PutAsync(key, Bytes("second"), "text/plain", Ct);

        Assert.Equal("second", await ReadAsync(key));
    }

    [Fact]
    public async Task Put_reads_a_stream_that_cannot_seek()
    {
        var key = NewKey();
        await using var source = new NonSeekableStream(Encoding.UTF8.GetBytes("streamed"));

        var stored = await Storage.PutAsync(key, source, "text/plain", Ct);

        Assert.Equal(8, stored.SizeBytes);
        Assert.Equal("streamed", await ReadAsync(key));
    }

    [Fact]
    public async Task Put_falls_back_to_a_generic_content_type_when_none_is_given()
    {
        var key = NewKey();

        var stored = await Storage.PutAsync(key, Bytes("x"), "", Ct);

        Assert.Equal("application/octet-stream", stored.ContentType);
    }

    // GetAsync

    [Fact]
    public async Task Get_returns_the_bytes_and_content_type_that_were_stored()
    {
        var key = NewKey();
        var stored = await Storage.PutAsync(key, Bytes("Zażółć"), "text/plain", Ct);

        await using var file = await Storage.GetAsync(key, Ct);

        Assert.NotNull(file);
        Assert.Equal("text/plain", file.ContentType);
        Assert.Equal(stored.SizeBytes, file.Length);
        Assert.Equal("Zażółć", await ReadAsync(key));
    }

    [Fact]
    public async Task Get_returns_null_for_a_missing_object()
        => Assert.Null(await Storage.GetAsync(NewKey(), Ct));

    // ExistsAsync

    [Fact]
    public async Task Exists_tells_a_stored_object_from_a_missing_one()
    {
        var key = NewKey();
        Assert.False(await Storage.ExistsAsync(key, Ct));

        await Storage.PutAsync(key, Bytes("x"), "text/plain", Ct);

        Assert.True(await Storage.ExistsAsync(key, Ct));
    }

    // DeleteAsync

    [Fact]
    public async Task Delete_removes_the_object()
    {
        var key = NewKey();
        await Storage.PutAsync(key, Bytes("x"), "text/plain", Ct);

        await Storage.DeleteAsync(key, Ct);

        Assert.False(await Storage.ExistsAsync(key, Ct));
    }

    [Fact]
    public async Task Delete_ignores_a_missing_object()
        => await Storage.DeleteAsync(NewKey(), Ct);

    // DeleteByPrefixAsync

    [Fact]
    public async Task DeleteByPrefix_removes_only_objects_under_that_prefix()
    {
        var area = $"prefix-{Guid.NewGuid():N}";
        var inside1 = $"tests/{area}/a/one";
        var inside2 = $"tests/{area}/b/two";
        var sibling = $"tests/{area}-other/three";

        foreach (var key in new[] { inside1, inside2, sibling })
            await Storage.PutAsync(key, Bytes("x"), "text/plain", Ct);

        // Without a trailing slash the prefix must still not swallow the sibling "<area>-other".
        await Storage.DeleteByPrefixAsync($"tests/{area}", Ct);

        Assert.False(await Storage.ExistsAsync(inside1, Ct));
        Assert.False(await Storage.ExistsAsync(inside2, Ct));
        Assert.True(await Storage.ExistsAsync(sibling, Ct));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("a/../b")]
    public async Task DeleteByPrefix_rejects_a_prefix_that_could_wipe_the_bucket(string prefix)
        => await Assert.ThrowsAsync<ArgumentException>(() => Storage.DeleteByPrefixAsync(prefix, Ct));

    // CreateDownloadUrlAsync

    [Fact]
    public async Task CreateDownloadUrl_is_not_supported_yet()
        => await Assert.ThrowsAsync<NotSupportedException>(
            () => Storage.CreateDownloadUrlAsync(NewKey(), TimeSpan.FromMinutes(5), cancellationToken: Ct));

    // Keys and failures

    [Fact]
    public async Task Methods_reject_an_invalid_key()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Storage.PutAsync("../x", Bytes("x"), "text/plain", Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => Storage.GetAsync("/x", Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => Storage.ExistsAsync("a//b", Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => Storage.DeleteAsync("", Ct));
    }

    [Fact]
    public async Task Wrong_credentials_surface_as_a_storage_exception()
    {
        var options = fixture.CreateOptions();
        options.SecretKey = "wrong";
        using var storage = new S3FileStorage(Microsoft.Extensions.Options.Options.Create(options));

        await Assert.ThrowsAsync<StorageException>(() => storage.ExistsAsync(NewKey(), Ct));
    }

    // StorageModule

    private static ServiceProvider BuildModule(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);

        new StorageModule().AddServices(services, configuration);

        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Module_starts_without_any_storage_settings_and_has_no_health_check()
    {
        await using var provider = BuildModule([]);

        await new StorageModule().InitializeAsync(provider, Ct);

        var health = provider.GetService<IOptions<HealthCheckServiceOptions>>();
        Assert.True(health is null || health.Value.Registrations.All(x => x.Name != "storage"));
    }

    [Fact]
    public async Task Module_rejects_incomplete_settings_on_startup()
    {
        await using var provider = BuildModule(new() { ["Storage:Bucket"] = "tests" });

        await Assert.ThrowsAsync<OptionsValidationException>(() => new StorageModule().InitializeAsync(provider, Ct));
    }

    [Fact]
    public async Task Module_registers_its_health_check_once_it_is_configured()
    {
        await using var provider = BuildModule(new() { ["Storage:Bucket"] = "tests" });

        var health = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>();
        Assert.Contains(health.Value.Registrations, x => x.Name == "storage");
    }

    /// <summary>
    /// A stream like an HTTP request body: readable once, with no length and no seeking.
    /// </summary>
    private sealed class NonSeekableStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
