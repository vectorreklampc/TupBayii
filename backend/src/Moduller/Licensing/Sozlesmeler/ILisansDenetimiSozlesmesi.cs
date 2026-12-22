namespace TupBayiProje.Moduller.Licensing.Sozlesmeler;

// SOT-LIC-001 / sozlesme §4: tek enforcement karar noktasinin cross-module
// portu. Sonuc yalniz primitif tasinir — Sozlesmeler Domain'e referans
// vermez; kararli ret kodlari (LIC_SUSPENDED, LIC_EXPIRED, LIC_YOK,
// DEV_REVOKED) sozlesme §4'te sabitlidir.
public sealed record LisansDenetimSonucu(bool Acik, string? RetKodu)
{
    public static readonly LisansDenetimSonucu TamErisim = new(true, null);

    public static LisansDenetimSonucu Ret(string kod) => new(false, kod);
}

// tenantId cagiran tarafindan DogrulanmisTenantBaglami'ndan verilir;
// cihazId istemci beyanidir — kayit/aktiflik server'da yeniden dogrulanir.
public interface ILisansDenetimiSozlesmesi
{
    Task<LisansDenetimSonucu> ErisimKontrolAsync(
        Guid tenantId, Guid cihazId, CancellationToken iptal = default);
}
