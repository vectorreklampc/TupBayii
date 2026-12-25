using Npgsql;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class PostgreSqlKonteyneriTests(PostgreSqlKonteyneri postgreSql)
{
    // Iki durum ayni govdeyi kosar: hangisi sonra kosarsa oncekinin biraktigi veritabanini gorur.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task OncekiTestinVeritabaniSonrakiTesteKalmaz(int _)
    {
        await using var yonetim = new NpgsqlConnection(postgreSql.YonetimBaglantiDizesi);
        await yonetim.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT count(*) FROM pg_database WHERE NOT datistemplate AND datname <> current_database()", yonetim);

        Assert.Equal(0L, await komut.ExecuteScalarAsync());

        // Havuzda acik kalan baglanti silmeyi engellememelidir.
        await using var baglanti = new NpgsqlConnection(await postgreSql.BosVeritabaniOlusturAsync());
        await baglanti.OpenAsync();
        Assert.Equal(1L, await komut.ExecuteScalarAsync());
    }
}
