namespace TupBayiProje.Moduller.Sync.Sozlesmeler;

// Sozlesme §4/§5 intake sonucu — durum string olarak acilir
// (Sozlesmeler Domain'e referans vermez); kapali kume
// Sync.Domain.SenkronKomutDurumu: KabulEdildi | Rejected | Conflicted.
//
// SonIslenenSira/EksikSiralar: §5 bosluk recovery protokolunun server
// beyani — istemci eksik sirayi kendi outbox'indan yeniden gonderir
// veya kalici bosluk olarak audit'ler (KAYIP_KOMUT).
public sealed record SenkronKomutSonuc(
    string Durum,
    bool Replay,
    string? TerminalKod,
    long SonIslenenSira,
    IReadOnlyList<long> EksikSiralar);
