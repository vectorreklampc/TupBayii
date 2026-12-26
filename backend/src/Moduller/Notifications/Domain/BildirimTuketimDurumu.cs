namespace TupBayiProje.Moduller.Notifications.Domain;

// Outbox tuketim kaydinin durumu. Isleniyor lease'li claim'dir; Islendi ve
// Karantina terminaldir. Karantina bounded retry tukenmesi veya kalici
// hatadir (sozlesme 5.2/5.3).
public enum BildirimTuketimDurumu
{
    Isleniyor = 0,
    Islendi = 1,
    Karantina = 2,
}
