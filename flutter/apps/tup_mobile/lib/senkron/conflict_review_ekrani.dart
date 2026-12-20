import 'package:material_ui/material_ui.dart';
import 'package:tup_sync/tup_sync.dart';

import '../kurye/kurye_tema.dart';

/// TBP-161 / sozlesme §4 + §6: Conflict Review ekrani — terminal
/// `Rejected`/`Conflicted` zarflari listeler, durum rozeti gosterir ve
/// kullanici aksiyonlarini (tekrar dene / discard) outbox sozlesmesine
/// baglar. Tekrar deneme §6 kuraliyla terminal zarfi duzenlemez — yeni
/// `komutId` + yeni `idempotencyKey` tasiyan YENI zarf uretir; orijinal
/// kayit gecmiste korunur.
class ConflictReviewEkrani extends StatefulWidget {
  const ConflictReviewEkrani({
    super.key,
    required this.depo,
    required this.tenantId,
    required this.cihazId,
  });

  final OutboxDeposu depo;
  final String tenantId;
  final String cihazId;

  @override
  State<ConflictReviewEkrani> createState() => _ConflictReviewEkraniState();
}

class _ConflictReviewEkraniState extends State<ConflictReviewEkrani> {
  List<OutboxZarf> _zarflar = const [];
  int _bekleyenSayisi = 0;
  bool _yukleniyor = true;

  /// Islemi sururen kartlar — cift dokunusta ikinci retry/discard
  /// uretimi engellenir (depodaki tek-retry unique'iyle birlikte).
  final Set<String> _islemde = {};

  @override
  void initState() {
    super.initState();
    _yukle();
  }

  Future<void> _yukle() async {
    final zarflar = await widget.depo.aksiyonBekleyenler(
      tenantId: widget.tenantId,
      cihazId: widget.cihazId,
    );
    final bekleyen = await widget.depo.bekleyenSayisi(
      tenantId: widget.tenantId,
      cihazId: widget.cihazId,
    );
    if (!mounted) return;
    setState(() {
      _zarflar = zarflar;
      _bekleyenSayisi = bekleyen;
      _yukleniyor = false;
    });
  }

  /// §6 retry: terminal zarf immutable kalir — islemin tekrar denenmesi
  /// yeni komutId + yeni idempotencyKey'li yeni bir zarftir (§2'nin
  /// "retry yeni key uretmez" kurali AYNI zarfin transport retry'ini
  /// kapsar; buradaki kullanici aksiyonu yeni bir intent'tir). Bagimli
  /// komutta `oncekiKomutId` orijinalin ONCULUNU tasir (reddedilen
  /// zarfin kendisini degil) ve `tekrarDenenenKomutId` bu zarfi isaret
  /// eder: koordinator terminal onculu bu bag uzerinden yerine-gecene
  /// cozumler, §4 zinciri retry'lar arasinda kopmaz.
  Future<void> _tekrarDene(OutboxZarf zarf) async {
    if (!_islemde.add(zarf.komutId)) return;
    try {
      // Yerine-gecen varsa ikinci retry uretme: Pending/Gonderiliyor ise
      // zaten ucusta; KabulEdildi ise yeni anahtarla ayni komut server'a
      // ikinci kez gider (dedupe'siz cift etki); terminal ise retry
      // karari yerine-gecenin kendi kartina aittir.
      final varOlan = await widget.depo.tekrarBul(zarf.komutId);
      if (varOlan != null) {
        await _yukle();
        return;
      }
      final sira = await widget.depo.sonrakiCihazSirasi(
        tenantId: widget.tenantId,
        cihazId: widget.cihazId,
      );
      final komutId = ZarfDogrulayici.yeniKomutId();
      final yeni = ZarfDogrulayici.uret(
        komutId: komutId,
        idempotencyKey: komutId,
        tenantBeyani: zarf.tenantBeyani,
        actorKullaniciId: zarf.actorKullaniciId,
        cihazId: zarf.cihazId,
        cihazSirasi: sira,
        komutTipi: zarf.komutTipi,
        payloadJson: zarf.payloadJson,
        oncekiKomutId: zarf.oncekiKomutId,
        tekrarDenenenKomutId: zarf.komutId,
      );
      try {
        await widget.depo.ekle(yeni);
      } on OutboxTekrarCakismasi {
        // Ayri ekran/işlem ayni terminal zarf icin yerine-geceni once
        // yazdi — unique kisit yakaladi; sessizce listeyi tazele.
      }
      await _yukle();
    } finally {
      _islemde.remove(zarf.komutId);
    }
  }

  Future<void> _discard(OutboxZarf zarf) async {
    if (!_islemde.add(zarf.komutId)) return;
    try {
      await widget.depo.discard(zarf.komutId);
      await _yukle();
    } finally {
      _islemde.remove(zarf.komutId);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: KuryeRenkler.tuval,
      body: Column(
        children: [
          KuryeUstBar(
            height: 150,
            child: Padding(
              padding: const EdgeInsets.fromLTRB(20, 14, 20, 18),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      IconButton(
                        onPressed: () => Navigator.of(context).maybePop(),
                        icon: const Icon(
                          Icons.arrow_back_ios_new,
                          color: KuryeRenkler.yuzey,
                          size: 18,
                        ),
                        tooltip: 'Geri',
                      ),
                      const SizedBox(width: 4),
                      const Expanded(
                        child: Text(
                          'Conflict Review',
                          style: TextStyle(
                            color: KuryeRenkler.yuzey,
                            fontSize: 18,
                            fontWeight: FontWeight.w700,
                          ),
                        ),
                      ),
                      if (_bekleyenSayisi > 0)
                        _SayiRozeti(
                          etiket: '$_bekleyenSayisi bekliyor',
                          renk: KuryeRenkler.turuncu,
                        ),
                    ],
                  ),
                  const SizedBox(height: 10),
                  Text(
                    'Çözüm bekleyen ${_zarflar.length} komut',
                    style: const TextStyle(
                      color: Color(0xCCFFFFFF),
                      fontSize: 13,
                    ),
                  ),
                ],
              ),
            ),
          ),
          Expanded(
            child: _yukleniyor
                ? const Center(child: CircularProgressIndicator())
                : _zarflar.isEmpty
                ? const _BosDurum()
                : RefreshIndicator(
                    onRefresh: _yukle,
                    child: ListView(
                      padding: const EdgeInsets.all(16),
                      children: [
                        for (final zarf in _zarflar) ...[
                          _ZarfKarti(
                            zarf: zarf,
                            onTekrar: () => _tekrarDene(zarf),
                            onDiscard: () => _discard(zarf),
                          ),
                          const SizedBox(height: 10),
                        ],
                      ],
                    ),
                  ),
          ),
        ],
      ),
    );
  }
}

class _BosDurum extends StatelessWidget {
  const _BosDurum();

  @override
  Widget build(BuildContext context) {
    return const Center(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(Icons.check_circle_outline, color: KuryeRenkler.yesil, size: 44),
          SizedBox(height: 10),
          Text(
            'Çözüm bekleyen komut yok',
            style: TextStyle(
              color: KuryeRenkler.metin,
              fontSize: 14,
              fontWeight: FontWeight.w600,
            ),
          ),
          SizedBox(height: 4),
          Text(
            'Tüm çevrimdışı komutlar işlendi.',
            style: TextStyle(color: KuryeRenkler.metinSoluk, fontSize: 12),
          ),
        ],
      ),
    );
  }
}

class _ZarfKarti extends StatelessWidget {
  const _ZarfKarti({
    required this.zarf,
    required this.onTekrar,
    required this.onDiscard,
  });

  final OutboxZarf zarf;
  final VoidCallback onTekrar;
  final VoidCallback onDiscard;

  @override
  Widget build(BuildContext context) {
    final conflict = zarf.durum == ZarfDurumu.conflicted;
    final rozetRenk = conflict ? KuryeRenkler.turuncu : KuryeRenkler.tehlike;
    final rozetEtiket = conflict ? 'Conflicted' : 'Rejected';
    return KuryeKart(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  zarf.komutTipi,
                  style: const TextStyle(
                    color: KuryeRenkler.metin,
                    fontSize: 14,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
              KuryeRozet(etiket: rozetEtiket, renk: rozetRenk),
            ],
          ),
          if (zarf.terminalKod != null) ...[
            const SizedBox(height: 8),
            KuryeRozet(
              etiket: zarf.terminalKod!,
              renk: KuryeRenkler.uyariMetni,
            ),
          ],
          if (zarf.terminalMesaj != null) ...[
            const SizedBox(height: 6),
            Text(
              zarf.terminalMesaj!,
              style: const TextStyle(
                color: KuryeRenkler.metinIkincil,
                fontSize: 12,
              ),
            ),
          ],
          const SizedBox(height: 8),
          Text(
            'Sıra ${zarf.cihazSirasi} · ${zarf.denemeSayisi} deneme',
            style: const TextStyle(
              color: KuryeRenkler.metinSoluk,
              fontSize: 11,
            ),
          ),
          const SizedBox(height: 10),
          Row(
            children: [
              Expanded(
                child: OutlinedButton(
                  onPressed: onTekrar,
                  style: OutlinedButton.styleFrom(
                    foregroundColor: KuryeRenkler.birincil,
                    side: const BorderSide(color: KuryeRenkler.birincil),
                    shape: RoundedRectangleBorder(
                      borderRadius: BorderRadius.circular(12),
                    ),
                    textStyle: const TextStyle(
                      fontSize: 13,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                  child: const Text('Tekrar dene'),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: OutlinedButton(
                  onPressed: onDiscard,
                  style: OutlinedButton.styleFrom(
                    foregroundColor: KuryeRenkler.metinIkincil,
                    side: const BorderSide(color: KuryeRenkler.sinir),
                    shape: RoundedRectangleBorder(
                      borderRadius: BorderRadius.circular(12),
                    ),
                    textStyle: const TextStyle(
                      fontSize: 13,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                  child: const Text('Kaldır'),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _SayiRozeti extends StatelessWidget {
  const _SayiRozeti({required this.etiket, required this.renk});

  final String etiket;
  final Color renk;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
      decoration: BoxDecoration(
        color: renk.withValues(alpha: 0.2),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: renk.withValues(alpha: 0.5)),
      ),
      child: Text(
        etiket,
        style: const TextStyle(
          color: KuryeRenkler.yuzey,
          fontSize: 11,
          fontWeight: FontWeight.w600,
        ),
      ),
    );
  }
}
