import 'package:test/test.dart';
import 'package:tup_api/tup_api.dart';

// TBP-249: contracts/openapi.json x-sensitive alanlari generated toString
// ciktisinda maskelenir; toJson wire verisi degismez.
void main() {
  const parola = 'Gizli-Parola-7f3a';
  const erisimTokeni = 'opak-erisim-tokeni-9c2e';

  test('OturumAcmaIstegi toString parolayi maskeler, toJson degismez', () {
    final istek = OturumAcmaIstegi(kullaniciAdi: 'pilot', parola: parola);

    final metin = istek.toString();
    expect(metin, isNot(contains(parola)));
    expect(metin, contains('***'));
    expect(metin, contains('pilot'));

    expect(istek.toJson(), {'kullaniciAdi': 'pilot', 'parola': parola});
    expect(OturumAcmaIstegi.fromJson(istek.toJson()), istek);
  });

  test('OturumYaniti toString erisim tokenini maskeler, toJson degismez', () {
    final sonaErme = DateTime.utc(2026, 10, 11, 12);
    final yanit = OturumYaniti(
      oturumId: '00000000-0000-0000-0000-000000000001',
      accessToken: erisimTokeni,
      tokenType: OturumYanitiTokenTypeEnum.bearer,
      sonaErmeZamaniUtc: sonaErme,
    );

    final metin = yanit.toString();
    expect(metin, isNot(contains(erisimTokeni)));
    expect(metin, contains('***'));
    expect(metin, contains('00000000-0000-0000-0000-000000000001'));

    expect(yanit.toJson(), {
      'oturumId': '00000000-0000-0000-0000-000000000001',
      'accessToken': erisimTokeni,
      'tokenType': 'Bearer',
      'sonaErmeZamaniUtc': sonaErme.toIso8601String(),
    });
    expect(OturumYaniti.fromJson(yanit.toJson()), yanit);
  });
}
