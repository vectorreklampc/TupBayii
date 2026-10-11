# tup_auth

Kimlik dogrulama oturumu ve yetki baglaminin siniridir. Genel HTTP istemcisi ve UI bilesenleri bu paketin sorumlulugu degildir.

`OturumYoneticisi`, `tup_api` generated `login`, `logout` ve `revokeSession` operasyonlarini cihazin native guvenli deposuyla birlestirir. Depolama `flutter_secure_storage` ile yapilir: Android'de Keystore anahtarlariyla sifrelenir, Windows'ta DPAPI ile kullanici hesabina baglanir. Parola saklanmaz; erisim tokeni yalniz guvenli depoda tutulur ve `toString`/hata ciktilarina yazilmaz.

- Basarisiz veya contract disi login yaniti depoya hicbir sey yazmaz.
- Suresi dolmus ya da okunamayan kayit okunurken silinir.
- `oturumKapat` yerel kaydi sunucu cevabindan once siler; sunucu kapatmayi dogrulayamazsa `false` doner ve sunucu oturumu sona erme zamanina kadar acik kalabilir.
