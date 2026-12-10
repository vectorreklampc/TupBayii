# Infrastructure

Bu dizin yerel ve uzak ortam altyapisi tanimlari icin kanonik koktur.

## Yerel Docker gelistirme ortami

`local/compose.yaml`, yerel gelistirme icin su servisleri calistirir:

- PostgreSQL: dogrudan erisim icin `localhost:5432`
- PgBouncer: uygulama baglantilari icin `localhost:6432`
- Redis: `localhost:6379`

PgBouncer `transaction` pooling modunda calisir. Uygulama Npgsql pooling'i acik
tutuyorsa baglanti dizesinde `No Reset On Close=true` kullanilmalidir. Protocol
prepared statement destegi `PGBOUNCER_MAX_PREPARED_STATEMENTS` ile aciktir.
Migration, veritabani olusturma ve PgBouncer yonetim islemleri `localhost:5432`
uzerinden dogrudan PostgreSQL'e baglanir; uygulama trafigi bu hatti kullanmaz.

Portlar yalnizca loopback arayuzune acilir. PostgreSQL ve Redis verileri named
volume'larda korunur.

Ilk calistirmadan once ornek yapilandirmayi kopyalayin ve iki bos parola alanini
guclu, yalnizca yerelde kullanilan degerlerle doldurun:

```powershell
Copy-Item infrastructure/local/.env.example infrastructure/local/.env
docker compose --env-file infrastructure/local/.env -f infrastructure/local/compose.yaml up -d --wait
```

Servislerin durumunu goruntulemek icin:

```powershell
docker compose --env-file infrastructure/local/.env -f infrastructure/local/compose.yaml ps
```

Ortami durdurmak icin:

```powershell
docker compose --env-file infrastructure/local/.env -f infrastructure/local/compose.yaml down
```

Verileri de silmek ancak acikca temiz bir yerel ortam istendiginde `down --volumes`
ile yapilmalidir.

`.env` dosyasi Git tarafindan izlenmez. Secret degerleri bu dizinde, Compose
taniminda, komut ciktisinda veya Git gecmisinde tutulamaz. Uzak ortam altyapisi ve
tenant veritabani yasam dongusu bu yerel temelin kapsami disindadir.

PgBouncer uyumluluk PoC'sini calistirmak icin Docker ayaktayken:

```powershell
dotnet test backend/tests/Entegrasyon/TupBayiProje.EntegrasyonTests/TupBayiProje.EntegrasyonTests.csproj --filter FullyQualifiedName~PgBouncerUyumlulukTests
```

Testler Docker yoksa atlanmaz. Kurulum hatasi, uyumluluk kanitinin uretilemedigini
gosteren bir test hatasi olarak raporlanir.

## OpenBao yerel pilotu (opt-in)

`local/compose.openbao.yaml`, mevcut PostgreSQL/PgBouncer/Redis duzenine dokunmadan
ayri bir OpenBao container'i ekler. Servis profili opt-in'dir; image digest pinlidir,
dev-mode kapali, TLS 1.2-1.3 ve kalici Raft/audit volume'lari aciktir. Host portu
yayinlanmaz; servis yalniz internal Docker aginda dinler.

Baslatmadan once operator, sentetik pilot icin `local/openbao/tls/server.crt` ve
`server.key` dosyalarini hostta olusturmali; bu dosyalar Git'e girmez. Config dosyasi
`local/openbao/tbp.hcl` icinde secret yoktur.

```powershell
docker compose --env-file infrastructure/local/.env `
  -f infrastructure/local/compose.yaml `
  -f infrastructure/local/compose.openbao.yaml `
  --profile openbao up -d openbao
docker compose -f infrastructure/local/compose.yaml `
  -f infrastructure/local/compose.openbao.yaml `
  --profile openbao ps
```

Container ilk acilista initialized degildir. Operator, yalniz internal ag icinden
HTTPS ile init/unseal yapmali; root token, unseal key, RoleID ve SecretID Compose env,
argv, repo, Jira veya log'a yazilmaz. Bootstrap sonrasi root token revoke edilmeden
runtime kullanimi baslatilmaz. Bu override production deployment veya credential
teslim kaniti degildir; API container'i ve operator→API wrapped teslim kanali ayri
TBP-60 dilimidir.

Bu override sentetik yerel pilot icindir. API container'i yalniz internal aglara baglanir; OpenBao host portu acilmaz.
API'nin `/run/tbp-private` alani `tmpfs`, `/run/tbp-teslim` alani API sahibi Unix socket volume'udur.
Operator container'i socket volume'unu salt-okunur baglar, `uid=2000,gid=2000` ile ve agsiz calisir.
Wrapped SecretID operator stdin'inden tek satir okunur, socket cercevesiyle gonderilir ve log/env/argv'ye yazilmaz.
API yalniz `SO_PEERCRED` ile `2000:2000` peer'i ve ASCII cerceveyi kabul eder; ilk basarili teslimden sonra
listener kapanir ve socket silinir. RoleID/CA host dosyalari salt-okunur bind edilir; Linux ext4'te API UID'si
tarafindan okunabilir `0600` olmalidir. Bu kanal production deployment veya insan kapanis karari degildir.

API pilotunu baslatmak icin `API_*_CONNECTION_FILE`, `TENANT_SECRET_ALLOWED_TARGET`, `OPENBAO_CA_FILE` ve
`OPENBAO_ROLE_ID_FILE` degerlerini yerel `.env` dosyasinda yalniz host dosya yollari olarak ayarlayin.
Baglanti dizesi degerleri Compose environment/inspect'e girmemelidir; kaynak dosyalar Ubuntu ext4'te
API UID 1654 sahibi ve `0600` izinli olmalidir. NTFS bind'leri gercek credential icin kullanilmaz:

```powershell
docker compose --env-file infrastructure/local/.env `
  -f infrastructure/local/compose.yaml -f infrastructure/local/compose.openbao.yaml `
  --profile openbao up -d --build api
```

Operator teslimi ayri ve tek kullanimliktir. Token'i komut satiri argumani, environment veya kalici dosya yerine
stdin'den verin; basarili ACK sonrasi operator container'i kapanir. Interaktif terminal girisinin echo/history
davranisi guvenli kanitlanmadan gercek token girmeyin; bu adim yalniz sentetik PoC'dir:

```powershell
docker compose --env-file infrastructure/local/.env `
  -f infrastructure/local/compose.yaml -f infrastructure/local/compose.openbao.yaml `
  --profile openbao --profile operator run --rm -T operator
# Komutun stdin'ine wrapped SecretID'yi yapistirin; operator yalniz sabit ACK/ret kodu yazar.
```

Sertifikanin SAN'i `openbao` adini icermelidir; `server.crt` self-signed olmali veya
ilgili CA zincirini icermelidir. Linux/WSL2 hostta `server.key`, container icindeki
100:1000 kullanicisinin okuyabilecegi izin/owner ile hazirlanmalidir. Init/unseal degerleri terminalde
operatora gosterilir; asagidaki ortam degiskenleri yalniz sertifika yoludur:

```powershell
docker compose -f infrastructure/local/compose.yaml `
  -f infrastructure/local/compose.openbao.yaml --profile openbao `
  exec -T openbao sh -lc 'BAO_ADDR=https://openbao:8200 BAO_CACERT=/openbao/config/tls/server.crt bao operator init -key-shares=1 -key-threshold=1'

docker compose -f infrastructure/local/compose.yaml `
  -f infrastructure/local/compose.openbao.yaml --profile openbao `
  exec openbao sh -lc 'BAO_ADDR=https://openbao:8200 BAO_CACERT=/openbao/config/tls/server.crt bao operator unseal'
```

```powershell
docker compose -f infrastructure/local/compose.yaml `
  -f infrastructure/local/compose.openbao.yaml `
  --profile openbao down
```

Bu komut ayni Compose projesindeki PostgreSQL, PgBouncer ve Redis'i de durdurur;
yalniz OpenBao'yu durdurmak icin `docker compose ... stop openbao` kullanin.

Yalniz `compose.yaml` ile `down --remove-orphans` calistirmak OpenBao pilotunu
yanlislikla silme riski tasir; iki dosyayi birlikte kullanin. `down --volumes`
yalniz atilabilir sentetik pilot verisi icin operator onayiyla kullanilabilir.
