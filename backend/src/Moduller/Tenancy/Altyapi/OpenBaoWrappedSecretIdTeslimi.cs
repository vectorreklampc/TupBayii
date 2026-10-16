namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// Sunum katmaninin kullanabilecegi tek teslim yuzeyi; ham OpenBao okuyucusu public degildir.
public static class OpenBaoWrappedSecretIdTeslimi
{
    public static void AtomikYayinla(string hedefYolu, string wrappedSecretId) =>
        OpenBaoAppRoleKimlikDosyasi.AtomikWrappedSecretIdYayinla(hedefYolu, wrappedSecretId);
}
