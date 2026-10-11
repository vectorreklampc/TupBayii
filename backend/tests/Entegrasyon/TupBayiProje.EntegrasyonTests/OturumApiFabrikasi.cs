using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TupBayiProje.EntegrasyonTests;

// Gercek API host'u: gercek PostgreSQL baglantisi, ayarlanabilir saat ve tum seviyelerde log yakalama.
internal sealed class OturumApiFabrikasi(string masterBaglantiDizesi, AyarlanabilirSaat saat) : WebApplicationFactory<Program>
{
    public KayitToplayici Kayitlar { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Master", masterBaglantiDizesi);
        builder.ConfigureLogging(log => log.SetMinimumLevel(LogLevel.Trace).AddProvider(Kayitlar));
        builder.ConfigureTestServices(servisler => servisler.AddSingleton<TimeProvider>(saat));
    }
}

internal sealed class AyarlanabilirSaat(DateTimeOffset baslangic) : TimeProvider
{
    private long _utcTicks = baslangic.UtcTicks;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _utcTicks), TimeSpan.Zero);

    public void Ilerlet(TimeSpan sure) => Interlocked.Add(ref _utcTicks, sure.Ticks);
}

internal sealed class KayitToplayici : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _satirlar = new();

    public string TumMetin => string.Join(Environment.NewLine, _satirlar);

    public ILogger CreateLogger(string categoryName) => new Kaydedici(_satirlar, categoryName);

    public void Dispose()
    {
    }

    private sealed class Kaydedici(ConcurrentQueue<string> satirlar, string kategori) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            satirlar.Enqueue($"{kategori} scope {state}");
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            satirlar.Enqueue($"{kategori} {logLevel} {formatter(state, exception)} {state} {exception}");
    }
}
