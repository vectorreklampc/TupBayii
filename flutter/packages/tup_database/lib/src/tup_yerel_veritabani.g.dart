// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tup_yerel_veritabani.dart';

// ignore_for_file: type=lint
class $YerelProjeksiyonlarTable extends YerelProjeksiyonlar
    with TableInfo<$YerelProjeksiyonlarTable, YerelProjeksiyonlarData> {
  @override
  final GeneratedDatabase attachedDatabase;
  final String? _alias;
  $YerelProjeksiyonlarTable(this.attachedDatabase, [this._alias]);
  static const VerificationMeta _anahtarMeta = const VerificationMeta(
    'anahtar',
  );
  @override
  late final GeneratedColumn<String> anahtar = GeneratedColumn<String>(
    'anahtar',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _kaynakMeta = const VerificationMeta('kaynak');
  @override
  late final GeneratedColumn<String> kaynak = GeneratedColumn<String>(
    'kaynak',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _veriJsonMeta = const VerificationMeta(
    'veriJson',
  );
  @override
  late final GeneratedColumn<String> veriJson = GeneratedColumn<String>(
    'veri_json',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _sonGuncellemeMeta = const VerificationMeta(
    'sonGuncelleme',
  );
  @override
  late final GeneratedColumn<DateTime> sonGuncelleme =
      GeneratedColumn<DateTime>(
        'son_guncelleme',
        aliasedName,
        true,
        type: DriftSqlType.dateTime,
        requiredDuringInsert: false,
      );
  static const VerificationMeta _kaynakRevizyonMeta = const VerificationMeta(
    'kaynakRevizyon',
  );
  @override
  late final GeneratedColumn<BigInt> kaynakRevizyon = GeneratedColumn<BigInt>(
    'kaynak_revizyon',
    aliasedName,
    false,
    type: DriftSqlType.bigInt,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _bekleyenYerelEtkiMeta = const VerificationMeta(
    'bekleyenYerelEtki',
  );
  @override
  late final GeneratedColumn<bool> bekleyenYerelEtki = GeneratedColumn<bool>(
    'bekleyen_yerel_etki',
    aliasedName,
    false,
    type: DriftSqlType.bool,
    requiredDuringInsert: false,
    defaultConstraints: GeneratedColumn.constraintIsAlways(
      'CHECK ("bekleyen_yerel_etki" IN (0, 1))',
    ),
    defaultValue: const Constant(false),
  );
  @override
  List<GeneratedColumn> get $columns => [
    anahtar,
    kaynak,
    veriJson,
    sonGuncelleme,
    kaynakRevizyon,
    bekleyenYerelEtki,
  ];
  @override
  String get aliasedName => _alias ?? actualTableName;
  @override
  String get actualTableName => $name;
  static const String $name = 'yerel_projeksiyonlar';
  @override
  VerificationContext validateIntegrity(
    Insertable<YerelProjeksiyonlarData> instance, {
    bool isInserting = false,
  }) {
    final context = VerificationContext();
    final data = instance.toColumns(true);
    if (data.containsKey('anahtar')) {
      context.handle(
        _anahtarMeta,
        anahtar.isAcceptableOrUnknown(data['anahtar']!, _anahtarMeta),
      );
    } else if (isInserting) {
      context.missing(_anahtarMeta);
    }
    if (data.containsKey('kaynak')) {
      context.handle(
        _kaynakMeta,
        kaynak.isAcceptableOrUnknown(data['kaynak']!, _kaynakMeta),
      );
    } else if (isInserting) {
      context.missing(_kaynakMeta);
    }
    if (data.containsKey('veri_json')) {
      context.handle(
        _veriJsonMeta,
        veriJson.isAcceptableOrUnknown(data['veri_json']!, _veriJsonMeta),
      );
    } else if (isInserting) {
      context.missing(_veriJsonMeta);
    }
    if (data.containsKey('son_guncelleme')) {
      context.handle(
        _sonGuncellemeMeta,
        sonGuncelleme.isAcceptableOrUnknown(
          data['son_guncelleme']!,
          _sonGuncellemeMeta,
        ),
      );
    }
    if (data.containsKey('kaynak_revizyon')) {
      context.handle(
        _kaynakRevizyonMeta,
        kaynakRevizyon.isAcceptableOrUnknown(
          data['kaynak_revizyon']!,
          _kaynakRevizyonMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_kaynakRevizyonMeta);
    }
    if (data.containsKey('bekleyen_yerel_etki')) {
      context.handle(
        _bekleyenYerelEtkiMeta,
        bekleyenYerelEtki.isAcceptableOrUnknown(
          data['bekleyen_yerel_etki']!,
          _bekleyenYerelEtkiMeta,
        ),
      );
    }
    return context;
  }

  @override
  Set<GeneratedColumn> get $primaryKey => {anahtar};
  @override
  YerelProjeksiyonlarData map(
    Map<String, dynamic> data, {
    String? tablePrefix,
  }) {
    final effectivePrefix = tablePrefix != null ? '$tablePrefix.' : '';
    return YerelProjeksiyonlarData(
      anahtar: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}anahtar'],
      )!,
      kaynak: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}kaynak'],
      )!,
      veriJson: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}veri_json'],
      )!,
      sonGuncelleme: attachedDatabase.typeMapping.read(
        DriftSqlType.dateTime,
        data['${effectivePrefix}son_guncelleme'],
      ),
      kaynakRevizyon: attachedDatabase.typeMapping.read(
        DriftSqlType.bigInt,
        data['${effectivePrefix}kaynak_revizyon'],
      )!,
      bekleyenYerelEtki: attachedDatabase.typeMapping.read(
        DriftSqlType.bool,
        data['${effectivePrefix}bekleyen_yerel_etki'],
      )!,
    );
  }

  @override
  $YerelProjeksiyonlarTable createAlias(String alias) {
    return $YerelProjeksiyonlarTable(attachedDatabase, alias);
  }
}

class YerelProjeksiyonlarData extends DataClass
    implements Insertable<YerelProjeksiyonlarData> {
  /// Projection satirinin stable kimligi, or. `musteri:{id}`, `katalog:urunler`.
  final String anahtar;

  /// Kapali kume projection turu: `katalog`, `musteri`, `gorev`.
  final String kaynak;

  /// Server'dan cekilen projection govdesi (JSON).
  final String veriJson;

  /// Son basarili server refresh zamani; null = hic yenilenmemis (stale).
  final DateTime? sonGuncelleme;

  /// Server tarafli revizyon — refresh karsilastirmasi ve stale
  /// degerlendirmesi icin kullanilir (sozlesme §6 `kaynak_revizyon`).
  final BigInt kaynakRevizyon;

  /// Kabul edilmemis yerel yazim etkisi: optimistic `yerelYazimUygula`
  /// set eder, komut sonuclaninca `yerelEtkiKaldir` temizler. Isaretli
  /// satir revizyonlu refresh tarafindan ezilemez (sozlesme §6).
  final bool bekleyenYerelEtki;
  const YerelProjeksiyonlarData({
    required this.anahtar,
    required this.kaynak,
    required this.veriJson,
    this.sonGuncelleme,
    required this.kaynakRevizyon,
    required this.bekleyenYerelEtki,
  });
  @override
  Map<String, Expression> toColumns(bool nullToAbsent) {
    final map = <String, Expression>{};
    map['anahtar'] = Variable<String>(anahtar);
    map['kaynak'] = Variable<String>(kaynak);
    map['veri_json'] = Variable<String>(veriJson);
    if (!nullToAbsent || sonGuncelleme != null) {
      map['son_guncelleme'] = Variable<DateTime>(sonGuncelleme);
    }
    map['kaynak_revizyon'] = Variable<BigInt>(kaynakRevizyon);
    map['bekleyen_yerel_etki'] = Variable<bool>(bekleyenYerelEtki);
    return map;
  }

  YerelProjeksiyonlarCompanion toCompanion(bool nullToAbsent) {
    return YerelProjeksiyonlarCompanion(
      anahtar: Value(anahtar),
      kaynak: Value(kaynak),
      veriJson: Value(veriJson),
      sonGuncelleme: sonGuncelleme == null && nullToAbsent
          ? const Value.absent()
          : Value(sonGuncelleme),
      kaynakRevizyon: Value(kaynakRevizyon),
      bekleyenYerelEtki: Value(bekleyenYerelEtki),
    );
  }

  factory YerelProjeksiyonlarData.fromJson(
    Map<String, dynamic> json, {
    ValueSerializer? serializer,
  }) {
    serializer ??= driftRuntimeOptions.defaultSerializer;
    return YerelProjeksiyonlarData(
      anahtar: serializer.fromJson<String>(json['anahtar']),
      kaynak: serializer.fromJson<String>(json['kaynak']),
      veriJson: serializer.fromJson<String>(json['veriJson']),
      sonGuncelleme: serializer.fromJson<DateTime?>(json['sonGuncelleme']),
      kaynakRevizyon: serializer.fromJson<BigInt>(json['kaynakRevizyon']),
      bekleyenYerelEtki: serializer.fromJson<bool>(json['bekleyenYerelEtki']),
    );
  }
  @override
  Map<String, dynamic> toJson({ValueSerializer? serializer}) {
    serializer ??= driftRuntimeOptions.defaultSerializer;
    return <String, dynamic>{
      'anahtar': serializer.toJson<String>(anahtar),
      'kaynak': serializer.toJson<String>(kaynak),
      'veriJson': serializer.toJson<String>(veriJson),
      'sonGuncelleme': serializer.toJson<DateTime?>(sonGuncelleme),
      'kaynakRevizyon': serializer.toJson<BigInt>(kaynakRevizyon),
      'bekleyenYerelEtki': serializer.toJson<bool>(bekleyenYerelEtki),
    };
  }

  YerelProjeksiyonlarData copyWith({
    String? anahtar,
    String? kaynak,
    String? veriJson,
    Value<DateTime?> sonGuncelleme = const Value.absent(),
    BigInt? kaynakRevizyon,
    bool? bekleyenYerelEtki,
  }) => YerelProjeksiyonlarData(
    anahtar: anahtar ?? this.anahtar,
    kaynak: kaynak ?? this.kaynak,
    veriJson: veriJson ?? this.veriJson,
    sonGuncelleme: sonGuncelleme.present
        ? sonGuncelleme.value
        : this.sonGuncelleme,
    kaynakRevizyon: kaynakRevizyon ?? this.kaynakRevizyon,
    bekleyenYerelEtki: bekleyenYerelEtki ?? this.bekleyenYerelEtki,
  );
  YerelProjeksiyonlarData copyWithCompanion(YerelProjeksiyonlarCompanion data) {
    return YerelProjeksiyonlarData(
      anahtar: data.anahtar.present ? data.anahtar.value : this.anahtar,
      kaynak: data.kaynak.present ? data.kaynak.value : this.kaynak,
      veriJson: data.veriJson.present ? data.veriJson.value : this.veriJson,
      sonGuncelleme: data.sonGuncelleme.present
          ? data.sonGuncelleme.value
          : this.sonGuncelleme,
      kaynakRevizyon: data.kaynakRevizyon.present
          ? data.kaynakRevizyon.value
          : this.kaynakRevizyon,
      bekleyenYerelEtki: data.bekleyenYerelEtki.present
          ? data.bekleyenYerelEtki.value
          : this.bekleyenYerelEtki,
    );
  }

  @override
  String toString() {
    return (StringBuffer('YerelProjeksiyonlarData(')
          ..write('anahtar: $anahtar, ')
          ..write('kaynak: $kaynak, ')
          ..write('veriJson: $veriJson, ')
          ..write('sonGuncelleme: $sonGuncelleme, ')
          ..write('kaynakRevizyon: $kaynakRevizyon, ')
          ..write('bekleyenYerelEtki: $bekleyenYerelEtki')
          ..write(')'))
        .toString();
  }

  @override
  int get hashCode => Object.hash(
    anahtar,
    kaynak,
    veriJson,
    sonGuncelleme,
    kaynakRevizyon,
    bekleyenYerelEtki,
  );
  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      (other is YerelProjeksiyonlarData &&
          other.anahtar == this.anahtar &&
          other.kaynak == this.kaynak &&
          other.veriJson == this.veriJson &&
          other.sonGuncelleme == this.sonGuncelleme &&
          other.kaynakRevizyon == this.kaynakRevizyon &&
          other.bekleyenYerelEtki == this.bekleyenYerelEtki);
}

class YerelProjeksiyonlarCompanion
    extends UpdateCompanion<YerelProjeksiyonlarData> {
  final Value<String> anahtar;
  final Value<String> kaynak;
  final Value<String> veriJson;
  final Value<DateTime?> sonGuncelleme;
  final Value<BigInt> kaynakRevizyon;
  final Value<bool> bekleyenYerelEtki;
  final Value<int> rowid;
  const YerelProjeksiyonlarCompanion({
    this.anahtar = const Value.absent(),
    this.kaynak = const Value.absent(),
    this.veriJson = const Value.absent(),
    this.sonGuncelleme = const Value.absent(),
    this.kaynakRevizyon = const Value.absent(),
    this.bekleyenYerelEtki = const Value.absent(),
    this.rowid = const Value.absent(),
  });
  YerelProjeksiyonlarCompanion.insert({
    required String anahtar,
    required String kaynak,
    required String veriJson,
    this.sonGuncelleme = const Value.absent(),
    required BigInt kaynakRevizyon,
    this.bekleyenYerelEtki = const Value.absent(),
    this.rowid = const Value.absent(),
  }) : anahtar = Value(anahtar),
       kaynak = Value(kaynak),
       veriJson = Value(veriJson),
       kaynakRevizyon = Value(kaynakRevizyon);
  static Insertable<YerelProjeksiyonlarData> custom({
    Expression<String>? anahtar,
    Expression<String>? kaynak,
    Expression<String>? veriJson,
    Expression<DateTime>? sonGuncelleme,
    Expression<BigInt>? kaynakRevizyon,
    Expression<bool>? bekleyenYerelEtki,
    Expression<int>? rowid,
  }) {
    return RawValuesInsertable({
      if (anahtar != null) 'anahtar': anahtar,
      if (kaynak != null) 'kaynak': kaynak,
      if (veriJson != null) 'veri_json': veriJson,
      if (sonGuncelleme != null) 'son_guncelleme': sonGuncelleme,
      if (kaynakRevizyon != null) 'kaynak_revizyon': kaynakRevizyon,
      if (bekleyenYerelEtki != null) 'bekleyen_yerel_etki': bekleyenYerelEtki,
      if (rowid != null) 'rowid': rowid,
    });
  }

  YerelProjeksiyonlarCompanion copyWith({
    Value<String>? anahtar,
    Value<String>? kaynak,
    Value<String>? veriJson,
    Value<DateTime?>? sonGuncelleme,
    Value<BigInt>? kaynakRevizyon,
    Value<bool>? bekleyenYerelEtki,
    Value<int>? rowid,
  }) {
    return YerelProjeksiyonlarCompanion(
      anahtar: anahtar ?? this.anahtar,
      kaynak: kaynak ?? this.kaynak,
      veriJson: veriJson ?? this.veriJson,
      sonGuncelleme: sonGuncelleme ?? this.sonGuncelleme,
      kaynakRevizyon: kaynakRevizyon ?? this.kaynakRevizyon,
      bekleyenYerelEtki: bekleyenYerelEtki ?? this.bekleyenYerelEtki,
      rowid: rowid ?? this.rowid,
    );
  }

  @override
  Map<String, Expression> toColumns(bool nullToAbsent) {
    final map = <String, Expression>{};
    if (anahtar.present) {
      map['anahtar'] = Variable<String>(anahtar.value);
    }
    if (kaynak.present) {
      map['kaynak'] = Variable<String>(kaynak.value);
    }
    if (veriJson.present) {
      map['veri_json'] = Variable<String>(veriJson.value);
    }
    if (sonGuncelleme.present) {
      map['son_guncelleme'] = Variable<DateTime>(sonGuncelleme.value);
    }
    if (kaynakRevizyon.present) {
      map['kaynak_revizyon'] = Variable<BigInt>(kaynakRevizyon.value);
    }
    if (bekleyenYerelEtki.present) {
      map['bekleyen_yerel_etki'] = Variable<bool>(bekleyenYerelEtki.value);
    }
    if (rowid.present) {
      map['rowid'] = Variable<int>(rowid.value);
    }
    return map;
  }

  @override
  String toString() {
    return (StringBuffer('YerelProjeksiyonlarCompanion(')
          ..write('anahtar: $anahtar, ')
          ..write('kaynak: $kaynak, ')
          ..write('veriJson: $veriJson, ')
          ..write('sonGuncelleme: $sonGuncelleme, ')
          ..write('kaynakRevizyon: $kaynakRevizyon, ')
          ..write('bekleyenYerelEtki: $bekleyenYerelEtki, ')
          ..write('rowid: $rowid')
          ..write(')'))
        .toString();
  }
}

class $SyncDurumTable extends SyncDurum
    with TableInfo<$SyncDurumTable, SyncDurumData> {
  @override
  final GeneratedDatabase attachedDatabase;
  final String? _alias;
  $SyncDurumTable(this.attachedDatabase, [this._alias]);
  static const VerificationMeta _tenantIdMeta = const VerificationMeta(
    'tenantId',
  );
  @override
  late final GeneratedColumn<String> tenantId = GeneratedColumn<String>(
    'tenant_id',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _cihazIdMeta = const VerificationMeta(
    'cihazId',
  );
  @override
  late final GeneratedColumn<String> cihazId = GeneratedColumn<String>(
    'cihaz_id',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _sonIslenenSiraMeta = const VerificationMeta(
    'sonIslenenSira',
  );
  @override
  late final GeneratedColumn<BigInt> sonIslenenSira = GeneratedColumn<BigInt>(
    'son_islenen_sira',
    aliasedName,
    false,
    type: DriftSqlType.bigInt,
    requiredDuringInsert: false,
    defaultValue: Constant(BigInt.zero),
  );
  static const VerificationMeta _sonSyncZamaniMeta = const VerificationMeta(
    'sonSyncZamani',
  );
  @override
  late final GeneratedColumn<DateTime> sonSyncZamani =
      GeneratedColumn<DateTime>(
        'son_sync_zamani',
        aliasedName,
        true,
        type: DriftSqlType.dateTime,
        requiredDuringInsert: false,
      );
  @override
  List<GeneratedColumn> get $columns => [
    tenantId,
    cihazId,
    sonIslenenSira,
    sonSyncZamani,
  ];
  @override
  String get aliasedName => _alias ?? actualTableName;
  @override
  String get actualTableName => $name;
  static const String $name = 'sync_durum';
  @override
  VerificationContext validateIntegrity(
    Insertable<SyncDurumData> instance, {
    bool isInserting = false,
  }) {
    final context = VerificationContext();
    final data = instance.toColumns(true);
    if (data.containsKey('tenant_id')) {
      context.handle(
        _tenantIdMeta,
        tenantId.isAcceptableOrUnknown(data['tenant_id']!, _tenantIdMeta),
      );
    } else if (isInserting) {
      context.missing(_tenantIdMeta);
    }
    if (data.containsKey('cihaz_id')) {
      context.handle(
        _cihazIdMeta,
        cihazId.isAcceptableOrUnknown(data['cihaz_id']!, _cihazIdMeta),
      );
    } else if (isInserting) {
      context.missing(_cihazIdMeta);
    }
    if (data.containsKey('son_islenen_sira')) {
      context.handle(
        _sonIslenenSiraMeta,
        sonIslenenSira.isAcceptableOrUnknown(
          data['son_islenen_sira']!,
          _sonIslenenSiraMeta,
        ),
      );
    }
    if (data.containsKey('son_sync_zamani')) {
      context.handle(
        _sonSyncZamaniMeta,
        sonSyncZamani.isAcceptableOrUnknown(
          data['son_sync_zamani']!,
          _sonSyncZamaniMeta,
        ),
      );
    }
    return context;
  }

  @override
  Set<GeneratedColumn> get $primaryKey => {tenantId, cihazId};
  @override
  SyncDurumData map(Map<String, dynamic> data, {String? tablePrefix}) {
    final effectivePrefix = tablePrefix != null ? '$tablePrefix.' : '';
    return SyncDurumData(
      tenantId: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}tenant_id'],
      )!,
      cihazId: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}cihaz_id'],
      )!,
      sonIslenenSira: attachedDatabase.typeMapping.read(
        DriftSqlType.bigInt,
        data['${effectivePrefix}son_islenen_sira'],
      )!,
      sonSyncZamani: attachedDatabase.typeMapping.read(
        DriftSqlType.dateTime,
        data['${effectivePrefix}son_sync_zamani'],
      ),
    );
  }

  @override
  $SyncDurumTable createAlias(String alias) {
    return $SyncDurumTable(attachedDatabase, alias);
  }
}

class SyncDurumData extends DataClass implements Insertable<SyncDurumData> {
  /// Tenant kimligi — server-side `(tenant, cihaz)` sira kapsaminin
  /// local karsiligi; `DogrulanmisTenantBaglami`'nin tenant'i.
  final String tenantId;

  /// Kayitli cihaz kimligi (sozlesme §2 `cihazId`).
  final String cihazId;

  /// Server'in son sync kabul cevabinda dondurdugu islenen sira (§5).
  final BigInt sonIslenenSira;

  /// Son basarili sync zamani; null = hic sync yapilmamis.
  final DateTime? sonSyncZamani;
  const SyncDurumData({
    required this.tenantId,
    required this.cihazId,
    required this.sonIslenenSira,
    this.sonSyncZamani,
  });
  @override
  Map<String, Expression> toColumns(bool nullToAbsent) {
    final map = <String, Expression>{};
    map['tenant_id'] = Variable<String>(tenantId);
    map['cihaz_id'] = Variable<String>(cihazId);
    map['son_islenen_sira'] = Variable<BigInt>(sonIslenenSira);
    if (!nullToAbsent || sonSyncZamani != null) {
      map['son_sync_zamani'] = Variable<DateTime>(sonSyncZamani);
    }
    return map;
  }

  SyncDurumCompanion toCompanion(bool nullToAbsent) {
    return SyncDurumCompanion(
      tenantId: Value(tenantId),
      cihazId: Value(cihazId),
      sonIslenenSira: Value(sonIslenenSira),
      sonSyncZamani: sonSyncZamani == null && nullToAbsent
          ? const Value.absent()
          : Value(sonSyncZamani),
    );
  }

  factory SyncDurumData.fromJson(
    Map<String, dynamic> json, {
    ValueSerializer? serializer,
  }) {
    serializer ??= driftRuntimeOptions.defaultSerializer;
    return SyncDurumData(
      tenantId: serializer.fromJson<String>(json['tenantId']),
      cihazId: serializer.fromJson<String>(json['cihazId']),
      sonIslenenSira: serializer.fromJson<BigInt>(json['sonIslenenSira']),
      sonSyncZamani: serializer.fromJson<DateTime?>(json['sonSyncZamani']),
    );
  }
  @override
  Map<String, dynamic> toJson({ValueSerializer? serializer}) {
    serializer ??= driftRuntimeOptions.defaultSerializer;
    return <String, dynamic>{
      'tenantId': serializer.toJson<String>(tenantId),
      'cihazId': serializer.toJson<String>(cihazId),
      'sonIslenenSira': serializer.toJson<BigInt>(sonIslenenSira),
      'sonSyncZamani': serializer.toJson<DateTime?>(sonSyncZamani),
    };
  }

  SyncDurumData copyWith({
    String? tenantId,
    String? cihazId,
    BigInt? sonIslenenSira,
    Value<DateTime?> sonSyncZamani = const Value.absent(),
  }) => SyncDurumData(
    tenantId: tenantId ?? this.tenantId,
    cihazId: cihazId ?? this.cihazId,
    sonIslenenSira: sonIslenenSira ?? this.sonIslenenSira,
    sonSyncZamani: sonSyncZamani.present
        ? sonSyncZamani.value
        : this.sonSyncZamani,
  );
  SyncDurumData copyWithCompanion(SyncDurumCompanion data) {
    return SyncDurumData(
      tenantId: data.tenantId.present ? data.tenantId.value : this.tenantId,
      cihazId: data.cihazId.present ? data.cihazId.value : this.cihazId,
      sonIslenenSira: data.sonIslenenSira.present
          ? data.sonIslenenSira.value
          : this.sonIslenenSira,
      sonSyncZamani: data.sonSyncZamani.present
          ? data.sonSyncZamani.value
          : this.sonSyncZamani,
    );
  }

  @override
  String toString() {
    return (StringBuffer('SyncDurumData(')
          ..write('tenantId: $tenantId, ')
          ..write('cihazId: $cihazId, ')
          ..write('sonIslenenSira: $sonIslenenSira, ')
          ..write('sonSyncZamani: $sonSyncZamani')
          ..write(')'))
        .toString();
  }

  @override
  int get hashCode =>
      Object.hash(tenantId, cihazId, sonIslenenSira, sonSyncZamani);
  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      (other is SyncDurumData &&
          other.tenantId == this.tenantId &&
          other.cihazId == this.cihazId &&
          other.sonIslenenSira == this.sonIslenenSira &&
          other.sonSyncZamani == this.sonSyncZamani);
}

class SyncDurumCompanion extends UpdateCompanion<SyncDurumData> {
  final Value<String> tenantId;
  final Value<String> cihazId;
  final Value<BigInt> sonIslenenSira;
  final Value<DateTime?> sonSyncZamani;
  final Value<int> rowid;
  const SyncDurumCompanion({
    this.tenantId = const Value.absent(),
    this.cihazId = const Value.absent(),
    this.sonIslenenSira = const Value.absent(),
    this.sonSyncZamani = const Value.absent(),
    this.rowid = const Value.absent(),
  });
  SyncDurumCompanion.insert({
    required String tenantId,
    required String cihazId,
    this.sonIslenenSira = const Value.absent(),
    this.sonSyncZamani = const Value.absent(),
    this.rowid = const Value.absent(),
  }) : tenantId = Value(tenantId),
       cihazId = Value(cihazId);
  static Insertable<SyncDurumData> custom({
    Expression<String>? tenantId,
    Expression<String>? cihazId,
    Expression<BigInt>? sonIslenenSira,
    Expression<DateTime>? sonSyncZamani,
    Expression<int>? rowid,
  }) {
    return RawValuesInsertable({
      if (tenantId != null) 'tenant_id': tenantId,
      if (cihazId != null) 'cihaz_id': cihazId,
      if (sonIslenenSira != null) 'son_islenen_sira': sonIslenenSira,
      if (sonSyncZamani != null) 'son_sync_zamani': sonSyncZamani,
      if (rowid != null) 'rowid': rowid,
    });
  }

  SyncDurumCompanion copyWith({
    Value<String>? tenantId,
    Value<String>? cihazId,
    Value<BigInt>? sonIslenenSira,
    Value<DateTime?>? sonSyncZamani,
    Value<int>? rowid,
  }) {
    return SyncDurumCompanion(
      tenantId: tenantId ?? this.tenantId,
      cihazId: cihazId ?? this.cihazId,
      sonIslenenSira: sonIslenenSira ?? this.sonIslenenSira,
      sonSyncZamani: sonSyncZamani ?? this.sonSyncZamani,
      rowid: rowid ?? this.rowid,
    );
  }

  @override
  Map<String, Expression> toColumns(bool nullToAbsent) {
    final map = <String, Expression>{};
    if (tenantId.present) {
      map['tenant_id'] = Variable<String>(tenantId.value);
    }
    if (cihazId.present) {
      map['cihaz_id'] = Variable<String>(cihazId.value);
    }
    if (sonIslenenSira.present) {
      map['son_islenen_sira'] = Variable<BigInt>(sonIslenenSira.value);
    }
    if (sonSyncZamani.present) {
      map['son_sync_zamani'] = Variable<DateTime>(sonSyncZamani.value);
    }
    if (rowid.present) {
      map['rowid'] = Variable<int>(rowid.value);
    }
    return map;
  }

  @override
  String toString() {
    return (StringBuffer('SyncDurumCompanion(')
          ..write('tenantId: $tenantId, ')
          ..write('cihazId: $cihazId, ')
          ..write('sonIslenenSira: $sonIslenenSira, ')
          ..write('sonSyncZamani: $sonSyncZamani, ')
          ..write('rowid: $rowid')
          ..write(')'))
        .toString();
  }
}

class $OutboxZarflariTable extends OutboxZarflari
    with TableInfo<$OutboxZarflariTable, OutboxZarfiSatir> {
  @override
  final GeneratedDatabase attachedDatabase;
  final String? _alias;
  $OutboxZarflariTable(this.attachedDatabase, [this._alias]);
  static const VerificationMeta _komutIdMeta = const VerificationMeta(
    'komutId',
  );
  @override
  late final GeneratedColumn<String> komutId = GeneratedColumn<String>(
    'komut_id',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _idempotencyKeyMeta = const VerificationMeta(
    'idempotencyKey',
  );
  @override
  late final GeneratedColumn<String> idempotencyKey = GeneratedColumn<String>(
    'idempotency_key',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _tenantBeyaniMeta = const VerificationMeta(
    'tenantBeyani',
  );
  @override
  late final GeneratedColumn<String> tenantBeyani = GeneratedColumn<String>(
    'tenant_beyani',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _actorKullaniciIdMeta = const VerificationMeta(
    'actorKullaniciId',
  );
  @override
  late final GeneratedColumn<String> actorKullaniciId = GeneratedColumn<String>(
    'actor_kullanici_id',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _cihazIdMeta = const VerificationMeta(
    'cihazId',
  );
  @override
  late final GeneratedColumn<String> cihazId = GeneratedColumn<String>(
    'cihaz_id',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _cihazSirasiMeta = const VerificationMeta(
    'cihazSirasi',
  );
  @override
  late final GeneratedColumn<BigInt> cihazSirasi = GeneratedColumn<BigInt>(
    'cihaz_sirasi',
    aliasedName,
    false,
    type: DriftSqlType.bigInt,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _komutTipiMeta = const VerificationMeta(
    'komutTipi',
  );
  @override
  late final GeneratedColumn<String> komutTipi = GeneratedColumn<String>(
    'komut_tipi',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _payloadJsonMeta = const VerificationMeta(
    'payloadJson',
  );
  @override
  late final GeneratedColumn<String> payloadJson = GeneratedColumn<String>(
    'payload_json',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _olusturmaZamaniClientMeta =
      const VerificationMeta('olusturmaZamaniClient');
  @override
  late final GeneratedColumn<DateTime> olusturmaZamaniClient =
      GeneratedColumn<DateTime>(
        'olusturma_zamani_client',
        aliasedName,
        false,
        type: DriftSqlType.dateTime,
        requiredDuringInsert: true,
      );
  static const VerificationMeta _oncekiKomutIdMeta = const VerificationMeta(
    'oncekiKomutId',
  );
  @override
  late final GeneratedColumn<String> oncekiKomutId = GeneratedColumn<String>(
    'onceki_komut_id',
    aliasedName,
    true,
    type: DriftSqlType.string,
    requiredDuringInsert: false,
  );
  static const VerificationMeta _tekrarDenenenKomutIdMeta =
      const VerificationMeta('tekrarDenenenKomutId');
  @override
  late final GeneratedColumn<String> tekrarDenenenKomutId =
      GeneratedColumn<String>(
        'tekrar_denenen_komut_id',
        aliasedName,
        true,
        type: DriftSqlType.string,
        requiredDuringInsert: false,
      );
  static const VerificationMeta _zarfRevizyonuMeta = const VerificationMeta(
    'zarfRevizyonu',
  );
  @override
  late final GeneratedColumn<int> zarfRevizyonu = GeneratedColumn<int>(
    'zarf_revizyonu',
    aliasedName,
    false,
    type: DriftSqlType.int,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _durumMeta = const VerificationMeta('durum');
  @override
  late final GeneratedColumn<String> durum = GeneratedColumn<String>(
    'durum',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _denemeSayisiMeta = const VerificationMeta(
    'denemeSayisi',
  );
  @override
  late final GeneratedColumn<int> denemeSayisi = GeneratedColumn<int>(
    'deneme_sayisi',
    aliasedName,
    false,
    type: DriftSqlType.int,
    requiredDuringInsert: false,
    defaultValue: const Constant(0),
  );
  static const VerificationMeta _sonDenemeZamaniMeta = const VerificationMeta(
    'sonDenemeZamani',
  );
  @override
  late final GeneratedColumn<DateTime> sonDenemeZamani =
      GeneratedColumn<DateTime>(
        'son_deneme_zamani',
        aliasedName,
        true,
        type: DriftSqlType.dateTime,
        requiredDuringInsert: false,
      );
  static const VerificationMeta _terminalKodMeta = const VerificationMeta(
    'terminalKod',
  );
  @override
  late final GeneratedColumn<String> terminalKod = GeneratedColumn<String>(
    'terminal_kod',
    aliasedName,
    true,
    type: DriftSqlType.string,
    requiredDuringInsert: false,
  );
  static const VerificationMeta _terminalMesajMeta = const VerificationMeta(
    'terminalMesaj',
  );
  @override
  late final GeneratedColumn<String> terminalMesaj = GeneratedColumn<String>(
    'terminal_mesaj',
    aliasedName,
    true,
    type: DriftSqlType.string,
    requiredDuringInsert: false,
  );
  static const VerificationMeta _discardZamaniMeta = const VerificationMeta(
    'discardZamani',
  );
  @override
  late final GeneratedColumn<DateTime> discardZamani =
      GeneratedColumn<DateTime>(
        'discard_zamani',
        aliasedName,
        true,
        type: DriftSqlType.dateTime,
        requiredDuringInsert: false,
      );
  static const VerificationMeta _kayitZamaniMeta = const VerificationMeta(
    'kayitZamani',
  );
  @override
  late final GeneratedColumn<DateTime> kayitZamani = GeneratedColumn<DateTime>(
    'kayit_zamani',
    aliasedName,
    false,
    type: DriftSqlType.dateTime,
    requiredDuringInsert: true,
  );
  @override
  List<GeneratedColumn> get $columns => [
    komutId,
    idempotencyKey,
    tenantBeyani,
    actorKullaniciId,
    cihazId,
    cihazSirasi,
    komutTipi,
    payloadJson,
    olusturmaZamaniClient,
    oncekiKomutId,
    tekrarDenenenKomutId,
    zarfRevizyonu,
    durum,
    denemeSayisi,
    sonDenemeZamani,
    terminalKod,
    terminalMesaj,
    discardZamani,
    kayitZamani,
  ];
  @override
  String get aliasedName => _alias ?? actualTableName;
  @override
  String get actualTableName => $name;
  static const String $name = 'outbox_zarflari';
  @override
  VerificationContext validateIntegrity(
    Insertable<OutboxZarfiSatir> instance, {
    bool isInserting = false,
  }) {
    final context = VerificationContext();
    final data = instance.toColumns(true);
    if (data.containsKey('komut_id')) {
      context.handle(
        _komutIdMeta,
        komutId.isAcceptableOrUnknown(data['komut_id']!, _komutIdMeta),
      );
    } else if (isInserting) {
      context.missing(_komutIdMeta);
    }
    if (data.containsKey('idempotency_key')) {
      context.handle(
        _idempotencyKeyMeta,
        idempotencyKey.isAcceptableOrUnknown(
          data['idempotency_key']!,
          _idempotencyKeyMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_idempotencyKeyMeta);
    }
    if (data.containsKey('tenant_beyani')) {
      context.handle(
        _tenantBeyaniMeta,
        tenantBeyani.isAcceptableOrUnknown(
          data['tenant_beyani']!,
          _tenantBeyaniMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_tenantBeyaniMeta);
    }
    if (data.containsKey('actor_kullanici_id')) {
      context.handle(
        _actorKullaniciIdMeta,
        actorKullaniciId.isAcceptableOrUnknown(
          data['actor_kullanici_id']!,
          _actorKullaniciIdMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_actorKullaniciIdMeta);
    }
    if (data.containsKey('cihaz_id')) {
      context.handle(
        _cihazIdMeta,
        cihazId.isAcceptableOrUnknown(data['cihaz_id']!, _cihazIdMeta),
      );
    } else if (isInserting) {
      context.missing(_cihazIdMeta);
    }
    if (data.containsKey('cihaz_sirasi')) {
      context.handle(
        _cihazSirasiMeta,
        cihazSirasi.isAcceptableOrUnknown(
          data['cihaz_sirasi']!,
          _cihazSirasiMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_cihazSirasiMeta);
    }
    if (data.containsKey('komut_tipi')) {
      context.handle(
        _komutTipiMeta,
        komutTipi.isAcceptableOrUnknown(data['komut_tipi']!, _komutTipiMeta),
      );
    } else if (isInserting) {
      context.missing(_komutTipiMeta);
    }
    if (data.containsKey('payload_json')) {
      context.handle(
        _payloadJsonMeta,
        payloadJson.isAcceptableOrUnknown(
          data['payload_json']!,
          _payloadJsonMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_payloadJsonMeta);
    }
    if (data.containsKey('olusturma_zamani_client')) {
      context.handle(
        _olusturmaZamaniClientMeta,
        olusturmaZamaniClient.isAcceptableOrUnknown(
          data['olusturma_zamani_client']!,
          _olusturmaZamaniClientMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_olusturmaZamaniClientMeta);
    }
    if (data.containsKey('onceki_komut_id')) {
      context.handle(
        _oncekiKomutIdMeta,
        oncekiKomutId.isAcceptableOrUnknown(
          data['onceki_komut_id']!,
          _oncekiKomutIdMeta,
        ),
      );
    }
    if (data.containsKey('tekrar_denenen_komut_id')) {
      context.handle(
        _tekrarDenenenKomutIdMeta,
        tekrarDenenenKomutId.isAcceptableOrUnknown(
          data['tekrar_denenen_komut_id']!,
          _tekrarDenenenKomutIdMeta,
        ),
      );
    }
    if (data.containsKey('zarf_revizyonu')) {
      context.handle(
        _zarfRevizyonuMeta,
        zarfRevizyonu.isAcceptableOrUnknown(
          data['zarf_revizyonu']!,
          _zarfRevizyonuMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_zarfRevizyonuMeta);
    }
    if (data.containsKey('durum')) {
      context.handle(
        _durumMeta,
        durum.isAcceptableOrUnknown(data['durum']!, _durumMeta),
      );
    } else if (isInserting) {
      context.missing(_durumMeta);
    }
    if (data.containsKey('deneme_sayisi')) {
      context.handle(
        _denemeSayisiMeta,
        denemeSayisi.isAcceptableOrUnknown(
          data['deneme_sayisi']!,
          _denemeSayisiMeta,
        ),
      );
    }
    if (data.containsKey('son_deneme_zamani')) {
      context.handle(
        _sonDenemeZamaniMeta,
        sonDenemeZamani.isAcceptableOrUnknown(
          data['son_deneme_zamani']!,
          _sonDenemeZamaniMeta,
        ),
      );
    }
    if (data.containsKey('terminal_kod')) {
      context.handle(
        _terminalKodMeta,
        terminalKod.isAcceptableOrUnknown(
          data['terminal_kod']!,
          _terminalKodMeta,
        ),
      );
    }
    if (data.containsKey('terminal_mesaj')) {
      context.handle(
        _terminalMesajMeta,
        terminalMesaj.isAcceptableOrUnknown(
          data['terminal_mesaj']!,
          _terminalMesajMeta,
        ),
      );
    }
    if (data.containsKey('discard_zamani')) {
      context.handle(
        _discardZamaniMeta,
        discardZamani.isAcceptableOrUnknown(
          data['discard_zamani']!,
          _discardZamaniMeta,
        ),
      );
    }
    if (data.containsKey('kayit_zamani')) {
      context.handle(
        _kayitZamaniMeta,
        kayitZamani.isAcceptableOrUnknown(
          data['kayit_zamani']!,
          _kayitZamaniMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_kayitZamaniMeta);
    }
    return context;
  }

  @override
  Set<GeneratedColumn> get $primaryKey => {komutId};
  @override
  List<Set<GeneratedColumn>> get uniqueKeys => [
    {tenantBeyani, cihazId, cihazSirasi},
    {tekrarDenenenKomutId},
  ];
  @override
  OutboxZarfiSatir map(Map<String, dynamic> data, {String? tablePrefix}) {
    final effectivePrefix = tablePrefix != null ? '$tablePrefix.' : '';
    return OutboxZarfiSatir(
      komutId: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}komut_id'],
      )!,
      idempotencyKey: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}idempotency_key'],
      )!,
      tenantBeyani: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}tenant_beyani'],
      )!,
      actorKullaniciId: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}actor_kullanici_id'],
      )!,
      cihazId: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}cihaz_id'],
      )!,
      cihazSirasi: attachedDatabase.typeMapping.read(
        DriftSqlType.bigInt,
        data['${effectivePrefix}cihaz_sirasi'],
      )!,
      komutTipi: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}komut_tipi'],
      )!,
      payloadJson: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}payload_json'],
      )!,
      olusturmaZamaniClient: attachedDatabase.typeMapping.read(
        DriftSqlType.dateTime,
        data['${effectivePrefix}olusturma_zamani_client'],
      )!,
      oncekiKomutId: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}onceki_komut_id'],
      ),
      tekrarDenenenKomutId: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}tekrar_denenen_komut_id'],
      ),
      zarfRevizyonu: attachedDatabase.typeMapping.read(
        DriftSqlType.int,
        data['${effectivePrefix}zarf_revizyonu'],
      )!,
      durum: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}durum'],
      )!,
      denemeSayisi: attachedDatabase.typeMapping.read(
        DriftSqlType.int,
        data['${effectivePrefix}deneme_sayisi'],
      )!,
      sonDenemeZamani: attachedDatabase.typeMapping.read(
        DriftSqlType.dateTime,
        data['${effectivePrefix}son_deneme_zamani'],
      ),
      terminalKod: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}terminal_kod'],
      ),
      terminalMesaj: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}terminal_mesaj'],
      ),
      discardZamani: attachedDatabase.typeMapping.read(
        DriftSqlType.dateTime,
        data['${effectivePrefix}discard_zamani'],
      ),
      kayitZamani: attachedDatabase.typeMapping.read(
        DriftSqlType.dateTime,
        data['${effectivePrefix}kayit_zamani'],
      )!,
    );
  }

  @override
  $OutboxZarflariTable createAlias(String alias) {
    return $OutboxZarflariTable(attachedDatabase, alias);
  }
}

class OutboxZarfiSatir extends DataClass
    implements Insertable<OutboxZarfiSatir> {
  /// Zarf kimligi (uuidv7) — dedupe dogal anahtari.
  final String komutId;

  /// Domain komutunun intent anahtari.
  final String idempotencyKey;

  /// Client tenant beyani — authority degildir.
  final String tenantBeyani;

  /// Komutu ureten kullanici.
  final String actorKullaniciId;

  /// Kayitli cihaz beyani.
  final String cihazId;

  /// Cihaz basina monoton sira; (tenantBeyani, cihazId, cihazSirasi)
  /// unique — sira kapsami sozlesme §5'teki (tenant, cihaz) ile ayni.
  final BigInt cihazSirasi;

  /// §3 matrisindeki komut tip adi.
  final String komutTipi;

  /// Domain komut govdesi (JSON).
  final String payloadJson;

  /// Bilgilendirme; siralama authority'si degildir.
  final DateTime olusturmaZamaniClient;

  /// §4 BAGIMLI_REDDEDILDI cascade baglantisi; null = bagimsiz.
  final String? oncekiKomutId;

  /// §6 retry baglantisi: bu zarf hangi terminal zarfin tekrar
  /// denemesidir; koordinator terminal onculu bu bagla cozumler.
  final String? tekrarDenenenKomutId;

  /// Envelope sema revizyonu.
  final int zarfRevizyonu;

  /// Kapali durum kumesi: Pending/Gonderiliyor/KabulEdildi/Rejected/Conflicted
  /// (table-level CHECK, asagida).
  final String durum;

  /// Basarisiz gonderim denemesi sayisi.
  final int denemeSayisi;
  final DateTime? sonDenemeZamani;

  /// Terminal sonucun kararli hata kodu (Rejected/Conflicted icin).
  final String? terminalKod;
  final String? terminalMesaj;

  /// §6 discard zamani; kayit gecmiste korunur.
  final DateTime? discardZamani;

  /// Local outbox'a yazim zamani.
  final DateTime kayitZamani;
  const OutboxZarfiSatir({
    required this.komutId,
    required this.idempotencyKey,
    required this.tenantBeyani,
    required this.actorKullaniciId,
    required this.cihazId,
    required this.cihazSirasi,
    required this.komutTipi,
    required this.payloadJson,
    required this.olusturmaZamaniClient,
    this.oncekiKomutId,
    this.tekrarDenenenKomutId,
    required this.zarfRevizyonu,
    required this.durum,
    required this.denemeSayisi,
    this.sonDenemeZamani,
    this.terminalKod,
    this.terminalMesaj,
    this.discardZamani,
    required this.kayitZamani,
  });
  @override
  Map<String, Expression> toColumns(bool nullToAbsent) {
    final map = <String, Expression>{};
    map['komut_id'] = Variable<String>(komutId);
    map['idempotency_key'] = Variable<String>(idempotencyKey);
    map['tenant_beyani'] = Variable<String>(tenantBeyani);
    map['actor_kullanici_id'] = Variable<String>(actorKullaniciId);
    map['cihaz_id'] = Variable<String>(cihazId);
    map['cihaz_sirasi'] = Variable<BigInt>(cihazSirasi);
    map['komut_tipi'] = Variable<String>(komutTipi);
    map['payload_json'] = Variable<String>(payloadJson);
    map['olusturma_zamani_client'] = Variable<DateTime>(olusturmaZamaniClient);
    if (!nullToAbsent || oncekiKomutId != null) {
      map['onceki_komut_id'] = Variable<String>(oncekiKomutId);
    }
    if (!nullToAbsent || tekrarDenenenKomutId != null) {
      map['tekrar_denenen_komut_id'] = Variable<String>(tekrarDenenenKomutId);
    }
    map['zarf_revizyonu'] = Variable<int>(zarfRevizyonu);
    map['durum'] = Variable<String>(durum);
    map['deneme_sayisi'] = Variable<int>(denemeSayisi);
    if (!nullToAbsent || sonDenemeZamani != null) {
      map['son_deneme_zamani'] = Variable<DateTime>(sonDenemeZamani);
    }
    if (!nullToAbsent || terminalKod != null) {
      map['terminal_kod'] = Variable<String>(terminalKod);
    }
    if (!nullToAbsent || terminalMesaj != null) {
      map['terminal_mesaj'] = Variable<String>(terminalMesaj);
    }
    if (!nullToAbsent || discardZamani != null) {
      map['discard_zamani'] = Variable<DateTime>(discardZamani);
    }
    map['kayit_zamani'] = Variable<DateTime>(kayitZamani);
    return map;
  }

  OutboxZarflariCompanion toCompanion(bool nullToAbsent) {
    return OutboxZarflariCompanion(
      komutId: Value(komutId),
      idempotencyKey: Value(idempotencyKey),
      tenantBeyani: Value(tenantBeyani),
      actorKullaniciId: Value(actorKullaniciId),
      cihazId: Value(cihazId),
      cihazSirasi: Value(cihazSirasi),
      komutTipi: Value(komutTipi),
      payloadJson: Value(payloadJson),
      olusturmaZamaniClient: Value(olusturmaZamaniClient),
      oncekiKomutId: oncekiKomutId == null && nullToAbsent
          ? const Value.absent()
          : Value(oncekiKomutId),
      tekrarDenenenKomutId: tekrarDenenenKomutId == null && nullToAbsent
          ? const Value.absent()
          : Value(tekrarDenenenKomutId),
      zarfRevizyonu: Value(zarfRevizyonu),
      durum: Value(durum),
      denemeSayisi: Value(denemeSayisi),
      sonDenemeZamani: sonDenemeZamani == null && nullToAbsent
          ? const Value.absent()
          : Value(sonDenemeZamani),
      terminalKod: terminalKod == null && nullToAbsent
          ? const Value.absent()
          : Value(terminalKod),
      terminalMesaj: terminalMesaj == null && nullToAbsent
          ? const Value.absent()
          : Value(terminalMesaj),
      discardZamani: discardZamani == null && nullToAbsent
          ? const Value.absent()
          : Value(discardZamani),
      kayitZamani: Value(kayitZamani),
    );
  }

  factory OutboxZarfiSatir.fromJson(
    Map<String, dynamic> json, {
    ValueSerializer? serializer,
  }) {
    serializer ??= driftRuntimeOptions.defaultSerializer;
    return OutboxZarfiSatir(
      komutId: serializer.fromJson<String>(json['komutId']),
      idempotencyKey: serializer.fromJson<String>(json['idempotencyKey']),
      tenantBeyani: serializer.fromJson<String>(json['tenantBeyani']),
      actorKullaniciId: serializer.fromJson<String>(json['actorKullaniciId']),
      cihazId: serializer.fromJson<String>(json['cihazId']),
      cihazSirasi: serializer.fromJson<BigInt>(json['cihazSirasi']),
      komutTipi: serializer.fromJson<String>(json['komutTipi']),
      payloadJson: serializer.fromJson<String>(json['payloadJson']),
      olusturmaZamaniClient: serializer.fromJson<DateTime>(
        json['olusturmaZamaniClient'],
      ),
      oncekiKomutId: serializer.fromJson<String?>(json['oncekiKomutId']),
      tekrarDenenenKomutId: serializer.fromJson<String?>(
        json['tekrarDenenenKomutId'],
      ),
      zarfRevizyonu: serializer.fromJson<int>(json['zarfRevizyonu']),
      durum: serializer.fromJson<String>(json['durum']),
      denemeSayisi: serializer.fromJson<int>(json['denemeSayisi']),
      sonDenemeZamani: serializer.fromJson<DateTime?>(json['sonDenemeZamani']),
      terminalKod: serializer.fromJson<String?>(json['terminalKod']),
      terminalMesaj: serializer.fromJson<String?>(json['terminalMesaj']),
      discardZamani: serializer.fromJson<DateTime?>(json['discardZamani']),
      kayitZamani: serializer.fromJson<DateTime>(json['kayitZamani']),
    );
  }
  @override
  Map<String, dynamic> toJson({ValueSerializer? serializer}) {
    serializer ??= driftRuntimeOptions.defaultSerializer;
    return <String, dynamic>{
      'komutId': serializer.toJson<String>(komutId),
      'idempotencyKey': serializer.toJson<String>(idempotencyKey),
      'tenantBeyani': serializer.toJson<String>(tenantBeyani),
      'actorKullaniciId': serializer.toJson<String>(actorKullaniciId),
      'cihazId': serializer.toJson<String>(cihazId),
      'cihazSirasi': serializer.toJson<BigInt>(cihazSirasi),
      'komutTipi': serializer.toJson<String>(komutTipi),
      'payloadJson': serializer.toJson<String>(payloadJson),
      'olusturmaZamaniClient': serializer.toJson<DateTime>(
        olusturmaZamaniClient,
      ),
      'oncekiKomutId': serializer.toJson<String?>(oncekiKomutId),
      'tekrarDenenenKomutId': serializer.toJson<String?>(tekrarDenenenKomutId),
      'zarfRevizyonu': serializer.toJson<int>(zarfRevizyonu),
      'durum': serializer.toJson<String>(durum),
      'denemeSayisi': serializer.toJson<int>(denemeSayisi),
      'sonDenemeZamani': serializer.toJson<DateTime?>(sonDenemeZamani),
      'terminalKod': serializer.toJson<String?>(terminalKod),
      'terminalMesaj': serializer.toJson<String?>(terminalMesaj),
      'discardZamani': serializer.toJson<DateTime?>(discardZamani),
      'kayitZamani': serializer.toJson<DateTime>(kayitZamani),
    };
  }

  OutboxZarfiSatir copyWith({
    String? komutId,
    String? idempotencyKey,
    String? tenantBeyani,
    String? actorKullaniciId,
    String? cihazId,
    BigInt? cihazSirasi,
    String? komutTipi,
    String? payloadJson,
    DateTime? olusturmaZamaniClient,
    Value<String?> oncekiKomutId = const Value.absent(),
    Value<String?> tekrarDenenenKomutId = const Value.absent(),
    int? zarfRevizyonu,
    String? durum,
    int? denemeSayisi,
    Value<DateTime?> sonDenemeZamani = const Value.absent(),
    Value<String?> terminalKod = const Value.absent(),
    Value<String?> terminalMesaj = const Value.absent(),
    Value<DateTime?> discardZamani = const Value.absent(),
    DateTime? kayitZamani,
  }) => OutboxZarfiSatir(
    komutId: komutId ?? this.komutId,
    idempotencyKey: idempotencyKey ?? this.idempotencyKey,
    tenantBeyani: tenantBeyani ?? this.tenantBeyani,
    actorKullaniciId: actorKullaniciId ?? this.actorKullaniciId,
    cihazId: cihazId ?? this.cihazId,
    cihazSirasi: cihazSirasi ?? this.cihazSirasi,
    komutTipi: komutTipi ?? this.komutTipi,
    payloadJson: payloadJson ?? this.payloadJson,
    olusturmaZamaniClient: olusturmaZamaniClient ?? this.olusturmaZamaniClient,
    oncekiKomutId: oncekiKomutId.present
        ? oncekiKomutId.value
        : this.oncekiKomutId,
    tekrarDenenenKomutId: tekrarDenenenKomutId.present
        ? tekrarDenenenKomutId.value
        : this.tekrarDenenenKomutId,
    zarfRevizyonu: zarfRevizyonu ?? this.zarfRevizyonu,
    durum: durum ?? this.durum,
    denemeSayisi: denemeSayisi ?? this.denemeSayisi,
    sonDenemeZamani: sonDenemeZamani.present
        ? sonDenemeZamani.value
        : this.sonDenemeZamani,
    terminalKod: terminalKod.present ? terminalKod.value : this.terminalKod,
    terminalMesaj: terminalMesaj.present
        ? terminalMesaj.value
        : this.terminalMesaj,
    discardZamani: discardZamani.present
        ? discardZamani.value
        : this.discardZamani,
    kayitZamani: kayitZamani ?? this.kayitZamani,
  );
  OutboxZarfiSatir copyWithCompanion(OutboxZarflariCompanion data) {
    return OutboxZarfiSatir(
      komutId: data.komutId.present ? data.komutId.value : this.komutId,
      idempotencyKey: data.idempotencyKey.present
          ? data.idempotencyKey.value
          : this.idempotencyKey,
      tenantBeyani: data.tenantBeyani.present
          ? data.tenantBeyani.value
          : this.tenantBeyani,
      actorKullaniciId: data.actorKullaniciId.present
          ? data.actorKullaniciId.value
          : this.actorKullaniciId,
      cihazId: data.cihazId.present ? data.cihazId.value : this.cihazId,
      cihazSirasi: data.cihazSirasi.present
          ? data.cihazSirasi.value
          : this.cihazSirasi,
      komutTipi: data.komutTipi.present ? data.komutTipi.value : this.komutTipi,
      payloadJson: data.payloadJson.present
          ? data.payloadJson.value
          : this.payloadJson,
      olusturmaZamaniClient: data.olusturmaZamaniClient.present
          ? data.olusturmaZamaniClient.value
          : this.olusturmaZamaniClient,
      oncekiKomutId: data.oncekiKomutId.present
          ? data.oncekiKomutId.value
          : this.oncekiKomutId,
      tekrarDenenenKomutId: data.tekrarDenenenKomutId.present
          ? data.tekrarDenenenKomutId.value
          : this.tekrarDenenenKomutId,
      zarfRevizyonu: data.zarfRevizyonu.present
          ? data.zarfRevizyonu.value
          : this.zarfRevizyonu,
      durum: data.durum.present ? data.durum.value : this.durum,
      denemeSayisi: data.denemeSayisi.present
          ? data.denemeSayisi.value
          : this.denemeSayisi,
      sonDenemeZamani: data.sonDenemeZamani.present
          ? data.sonDenemeZamani.value
          : this.sonDenemeZamani,
      terminalKod: data.terminalKod.present
          ? data.terminalKod.value
          : this.terminalKod,
      terminalMesaj: data.terminalMesaj.present
          ? data.terminalMesaj.value
          : this.terminalMesaj,
      discardZamani: data.discardZamani.present
          ? data.discardZamani.value
          : this.discardZamani,
      kayitZamani: data.kayitZamani.present
          ? data.kayitZamani.value
          : this.kayitZamani,
    );
  }

  @override
  String toString() {
    return (StringBuffer('OutboxZarfiSatir(')
          ..write('komutId: $komutId, ')
          ..write('idempotencyKey: $idempotencyKey, ')
          ..write('tenantBeyani: $tenantBeyani, ')
          ..write('actorKullaniciId: $actorKullaniciId, ')
          ..write('cihazId: $cihazId, ')
          ..write('cihazSirasi: $cihazSirasi, ')
          ..write('komutTipi: $komutTipi, ')
          ..write('payloadJson: $payloadJson, ')
          ..write('olusturmaZamaniClient: $olusturmaZamaniClient, ')
          ..write('oncekiKomutId: $oncekiKomutId, ')
          ..write('tekrarDenenenKomutId: $tekrarDenenenKomutId, ')
          ..write('zarfRevizyonu: $zarfRevizyonu, ')
          ..write('durum: $durum, ')
          ..write('denemeSayisi: $denemeSayisi, ')
          ..write('sonDenemeZamani: $sonDenemeZamani, ')
          ..write('terminalKod: $terminalKod, ')
          ..write('terminalMesaj: $terminalMesaj, ')
          ..write('discardZamani: $discardZamani, ')
          ..write('kayitZamani: $kayitZamani')
          ..write(')'))
        .toString();
  }

  @override
  int get hashCode => Object.hash(
    komutId,
    idempotencyKey,
    tenantBeyani,
    actorKullaniciId,
    cihazId,
    cihazSirasi,
    komutTipi,
    payloadJson,
    olusturmaZamaniClient,
    oncekiKomutId,
    tekrarDenenenKomutId,
    zarfRevizyonu,
    durum,
    denemeSayisi,
    sonDenemeZamani,
    terminalKod,
    terminalMesaj,
    discardZamani,
    kayitZamani,
  );
  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      (other is OutboxZarfiSatir &&
          other.komutId == this.komutId &&
          other.idempotencyKey == this.idempotencyKey &&
          other.tenantBeyani == this.tenantBeyani &&
          other.actorKullaniciId == this.actorKullaniciId &&
          other.cihazId == this.cihazId &&
          other.cihazSirasi == this.cihazSirasi &&
          other.komutTipi == this.komutTipi &&
          other.payloadJson == this.payloadJson &&
          other.olusturmaZamaniClient == this.olusturmaZamaniClient &&
          other.oncekiKomutId == this.oncekiKomutId &&
          other.tekrarDenenenKomutId == this.tekrarDenenenKomutId &&
          other.zarfRevizyonu == this.zarfRevizyonu &&
          other.durum == this.durum &&
          other.denemeSayisi == this.denemeSayisi &&
          other.sonDenemeZamani == this.sonDenemeZamani &&
          other.terminalKod == this.terminalKod &&
          other.terminalMesaj == this.terminalMesaj &&
          other.discardZamani == this.discardZamani &&
          other.kayitZamani == this.kayitZamani);
}

class OutboxZarflariCompanion extends UpdateCompanion<OutboxZarfiSatir> {
  final Value<String> komutId;
  final Value<String> idempotencyKey;
  final Value<String> tenantBeyani;
  final Value<String> actorKullaniciId;
  final Value<String> cihazId;
  final Value<BigInt> cihazSirasi;
  final Value<String> komutTipi;
  final Value<String> payloadJson;
  final Value<DateTime> olusturmaZamaniClient;
  final Value<String?> oncekiKomutId;
  final Value<String?> tekrarDenenenKomutId;
  final Value<int> zarfRevizyonu;
  final Value<String> durum;
  final Value<int> denemeSayisi;
  final Value<DateTime?> sonDenemeZamani;
  final Value<String?> terminalKod;
  final Value<String?> terminalMesaj;
  final Value<DateTime?> discardZamani;
  final Value<DateTime> kayitZamani;
  final Value<int> rowid;
  const OutboxZarflariCompanion({
    this.komutId = const Value.absent(),
    this.idempotencyKey = const Value.absent(),
    this.tenantBeyani = const Value.absent(),
    this.actorKullaniciId = const Value.absent(),
    this.cihazId = const Value.absent(),
    this.cihazSirasi = const Value.absent(),
    this.komutTipi = const Value.absent(),
    this.payloadJson = const Value.absent(),
    this.olusturmaZamaniClient = const Value.absent(),
    this.oncekiKomutId = const Value.absent(),
    this.tekrarDenenenKomutId = const Value.absent(),
    this.zarfRevizyonu = const Value.absent(),
    this.durum = const Value.absent(),
    this.denemeSayisi = const Value.absent(),
    this.sonDenemeZamani = const Value.absent(),
    this.terminalKod = const Value.absent(),
    this.terminalMesaj = const Value.absent(),
    this.discardZamani = const Value.absent(),
    this.kayitZamani = const Value.absent(),
    this.rowid = const Value.absent(),
  });
  OutboxZarflariCompanion.insert({
    required String komutId,
    required String idempotencyKey,
    required String tenantBeyani,
    required String actorKullaniciId,
    required String cihazId,
    required BigInt cihazSirasi,
    required String komutTipi,
    required String payloadJson,
    required DateTime olusturmaZamaniClient,
    this.oncekiKomutId = const Value.absent(),
    this.tekrarDenenenKomutId = const Value.absent(),
    required int zarfRevizyonu,
    required String durum,
    this.denemeSayisi = const Value.absent(),
    this.sonDenemeZamani = const Value.absent(),
    this.terminalKod = const Value.absent(),
    this.terminalMesaj = const Value.absent(),
    this.discardZamani = const Value.absent(),
    required DateTime kayitZamani,
    this.rowid = const Value.absent(),
  }) : komutId = Value(komutId),
       idempotencyKey = Value(idempotencyKey),
       tenantBeyani = Value(tenantBeyani),
       actorKullaniciId = Value(actorKullaniciId),
       cihazId = Value(cihazId),
       cihazSirasi = Value(cihazSirasi),
       komutTipi = Value(komutTipi),
       payloadJson = Value(payloadJson),
       olusturmaZamaniClient = Value(olusturmaZamaniClient),
       zarfRevizyonu = Value(zarfRevizyonu),
       durum = Value(durum),
       kayitZamani = Value(kayitZamani);
  static Insertable<OutboxZarfiSatir> custom({
    Expression<String>? komutId,
    Expression<String>? idempotencyKey,
    Expression<String>? tenantBeyani,
    Expression<String>? actorKullaniciId,
    Expression<String>? cihazId,
    Expression<BigInt>? cihazSirasi,
    Expression<String>? komutTipi,
    Expression<String>? payloadJson,
    Expression<DateTime>? olusturmaZamaniClient,
    Expression<String>? oncekiKomutId,
    Expression<String>? tekrarDenenenKomutId,
    Expression<int>? zarfRevizyonu,
    Expression<String>? durum,
    Expression<int>? denemeSayisi,
    Expression<DateTime>? sonDenemeZamani,
    Expression<String>? terminalKod,
    Expression<String>? terminalMesaj,
    Expression<DateTime>? discardZamani,
    Expression<DateTime>? kayitZamani,
    Expression<int>? rowid,
  }) {
    return RawValuesInsertable({
      if (komutId != null) 'komut_id': komutId,
      if (idempotencyKey != null) 'idempotency_key': idempotencyKey,
      if (tenantBeyani != null) 'tenant_beyani': tenantBeyani,
      if (actorKullaniciId != null) 'actor_kullanici_id': actorKullaniciId,
      if (cihazId != null) 'cihaz_id': cihazId,
      if (cihazSirasi != null) 'cihaz_sirasi': cihazSirasi,
      if (komutTipi != null) 'komut_tipi': komutTipi,
      if (payloadJson != null) 'payload_json': payloadJson,
      if (olusturmaZamaniClient != null)
        'olusturma_zamani_client': olusturmaZamaniClient,
      if (oncekiKomutId != null) 'onceki_komut_id': oncekiKomutId,
      if (tekrarDenenenKomutId != null)
        'tekrar_denenen_komut_id': tekrarDenenenKomutId,
      if (zarfRevizyonu != null) 'zarf_revizyonu': zarfRevizyonu,
      if (durum != null) 'durum': durum,
      if (denemeSayisi != null) 'deneme_sayisi': denemeSayisi,
      if (sonDenemeZamani != null) 'son_deneme_zamani': sonDenemeZamani,
      if (terminalKod != null) 'terminal_kod': terminalKod,
      if (terminalMesaj != null) 'terminal_mesaj': terminalMesaj,
      if (discardZamani != null) 'discard_zamani': discardZamani,
      if (kayitZamani != null) 'kayit_zamani': kayitZamani,
      if (rowid != null) 'rowid': rowid,
    });
  }

  OutboxZarflariCompanion copyWith({
    Value<String>? komutId,
    Value<String>? idempotencyKey,
    Value<String>? tenantBeyani,
    Value<String>? actorKullaniciId,
    Value<String>? cihazId,
    Value<BigInt>? cihazSirasi,
    Value<String>? komutTipi,
    Value<String>? payloadJson,
    Value<DateTime>? olusturmaZamaniClient,
    Value<String?>? oncekiKomutId,
    Value<String?>? tekrarDenenenKomutId,
    Value<int>? zarfRevizyonu,
    Value<String>? durum,
    Value<int>? denemeSayisi,
    Value<DateTime?>? sonDenemeZamani,
    Value<String?>? terminalKod,
    Value<String?>? terminalMesaj,
    Value<DateTime?>? discardZamani,
    Value<DateTime>? kayitZamani,
    Value<int>? rowid,
  }) {
    return OutboxZarflariCompanion(
      komutId: komutId ?? this.komutId,
      idempotencyKey: idempotencyKey ?? this.idempotencyKey,
      tenantBeyani: tenantBeyani ?? this.tenantBeyani,
      actorKullaniciId: actorKullaniciId ?? this.actorKullaniciId,
      cihazId: cihazId ?? this.cihazId,
      cihazSirasi: cihazSirasi ?? this.cihazSirasi,
      komutTipi: komutTipi ?? this.komutTipi,
      payloadJson: payloadJson ?? this.payloadJson,
      olusturmaZamaniClient:
          olusturmaZamaniClient ?? this.olusturmaZamaniClient,
      oncekiKomutId: oncekiKomutId ?? this.oncekiKomutId,
      tekrarDenenenKomutId: tekrarDenenenKomutId ?? this.tekrarDenenenKomutId,
      zarfRevizyonu: zarfRevizyonu ?? this.zarfRevizyonu,
      durum: durum ?? this.durum,
      denemeSayisi: denemeSayisi ?? this.denemeSayisi,
      sonDenemeZamani: sonDenemeZamani ?? this.sonDenemeZamani,
      terminalKod: terminalKod ?? this.terminalKod,
      terminalMesaj: terminalMesaj ?? this.terminalMesaj,
      discardZamani: discardZamani ?? this.discardZamani,
      kayitZamani: kayitZamani ?? this.kayitZamani,
      rowid: rowid ?? this.rowid,
    );
  }

  @override
  Map<String, Expression> toColumns(bool nullToAbsent) {
    final map = <String, Expression>{};
    if (komutId.present) {
      map['komut_id'] = Variable<String>(komutId.value);
    }
    if (idempotencyKey.present) {
      map['idempotency_key'] = Variable<String>(idempotencyKey.value);
    }
    if (tenantBeyani.present) {
      map['tenant_beyani'] = Variable<String>(tenantBeyani.value);
    }
    if (actorKullaniciId.present) {
      map['actor_kullanici_id'] = Variable<String>(actorKullaniciId.value);
    }
    if (cihazId.present) {
      map['cihaz_id'] = Variable<String>(cihazId.value);
    }
    if (cihazSirasi.present) {
      map['cihaz_sirasi'] = Variable<BigInt>(cihazSirasi.value);
    }
    if (komutTipi.present) {
      map['komut_tipi'] = Variable<String>(komutTipi.value);
    }
    if (payloadJson.present) {
      map['payload_json'] = Variable<String>(payloadJson.value);
    }
    if (olusturmaZamaniClient.present) {
      map['olusturma_zamani_client'] = Variable<DateTime>(
        olusturmaZamaniClient.value,
      );
    }
    if (oncekiKomutId.present) {
      map['onceki_komut_id'] = Variable<String>(oncekiKomutId.value);
    }
    if (tekrarDenenenKomutId.present) {
      map['tekrar_denenen_komut_id'] = Variable<String>(
        tekrarDenenenKomutId.value,
      );
    }
    if (zarfRevizyonu.present) {
      map['zarf_revizyonu'] = Variable<int>(zarfRevizyonu.value);
    }
    if (durum.present) {
      map['durum'] = Variable<String>(durum.value);
    }
    if (denemeSayisi.present) {
      map['deneme_sayisi'] = Variable<int>(denemeSayisi.value);
    }
    if (sonDenemeZamani.present) {
      map['son_deneme_zamani'] = Variable<DateTime>(sonDenemeZamani.value);
    }
    if (terminalKod.present) {
      map['terminal_kod'] = Variable<String>(terminalKod.value);
    }
    if (terminalMesaj.present) {
      map['terminal_mesaj'] = Variable<String>(terminalMesaj.value);
    }
    if (discardZamani.present) {
      map['discard_zamani'] = Variable<DateTime>(discardZamani.value);
    }
    if (kayitZamani.present) {
      map['kayit_zamani'] = Variable<DateTime>(kayitZamani.value);
    }
    if (rowid.present) {
      map['rowid'] = Variable<int>(rowid.value);
    }
    return map;
  }

  @override
  String toString() {
    return (StringBuffer('OutboxZarflariCompanion(')
          ..write('komutId: $komutId, ')
          ..write('idempotencyKey: $idempotencyKey, ')
          ..write('tenantBeyani: $tenantBeyani, ')
          ..write('actorKullaniciId: $actorKullaniciId, ')
          ..write('cihazId: $cihazId, ')
          ..write('cihazSirasi: $cihazSirasi, ')
          ..write('komutTipi: $komutTipi, ')
          ..write('payloadJson: $payloadJson, ')
          ..write('olusturmaZamaniClient: $olusturmaZamaniClient, ')
          ..write('oncekiKomutId: $oncekiKomutId, ')
          ..write('tekrarDenenenKomutId: $tekrarDenenenKomutId, ')
          ..write('zarfRevizyonu: $zarfRevizyonu, ')
          ..write('durum: $durum, ')
          ..write('denemeSayisi: $denemeSayisi, ')
          ..write('sonDenemeZamani: $sonDenemeZamani, ')
          ..write('terminalKod: $terminalKod, ')
          ..write('terminalMesaj: $terminalMesaj, ')
          ..write('discardZamani: $discardZamani, ')
          ..write('kayitZamani: $kayitZamani, ')
          ..write('rowid: $rowid')
          ..write(')'))
        .toString();
  }
}

class $BekleyenGonderimlerTable extends BekleyenGonderimler
    with TableInfo<$BekleyenGonderimlerTable, BekleyenGonderim> {
  @override
  final GeneratedDatabase attachedDatabase;
  final String? _alias;
  $BekleyenGonderimlerTable(this.attachedDatabase, [this._alias]);
  static const VerificationMeta _idempotencyKeyMeta = const VerificationMeta(
    'idempotencyKey',
  );
  @override
  late final GeneratedColumn<String> idempotencyKey = GeneratedColumn<String>(
    'idempotency_key',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _kullaniciIdMeta = const VerificationMeta(
    'kullaniciId',
  );
  @override
  late final GeneratedColumn<String> kullaniciId = GeneratedColumn<String>(
    'kullanici_id',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _istekJsonMeta = const VerificationMeta(
    'istekJson',
  );
  @override
  late final GeneratedColumn<String> istekJson = GeneratedColumn<String>(
    'istek_json',
    aliasedName,
    false,
    type: DriftSqlType.string,
    requiredDuringInsert: true,
  );
  static const VerificationMeta _olusturmaZamaniMeta = const VerificationMeta(
    'olusturmaZamani',
  );
  @override
  late final GeneratedColumn<DateTime> olusturmaZamani =
      GeneratedColumn<DateTime>(
        'olusturma_zamani',
        aliasedName,
        false,
        type: DriftSqlType.dateTime,
        requiredDuringInsert: true,
      );
  static const VerificationMeta _kapatmaZamaniMeta = const VerificationMeta(
    'kapatmaZamani',
  );
  @override
  late final GeneratedColumn<DateTime> kapatmaZamani =
      GeneratedColumn<DateTime>(
        'kapatma_zamani',
        aliasedName,
        true,
        type: DriftSqlType.dateTime,
        requiredDuringInsert: false,
      );
  @override
  List<GeneratedColumn> get $columns => [
    idempotencyKey,
    kullaniciId,
    istekJson,
    olusturmaZamani,
    kapatmaZamani,
  ];
  @override
  String get aliasedName => _alias ?? actualTableName;
  @override
  String get actualTableName => $name;
  static const String $name = 'bekleyen_gonderimler';
  @override
  VerificationContext validateIntegrity(
    Insertable<BekleyenGonderim> instance, {
    bool isInserting = false,
  }) {
    final context = VerificationContext();
    final data = instance.toColumns(true);
    if (data.containsKey('idempotency_key')) {
      context.handle(
        _idempotencyKeyMeta,
        idempotencyKey.isAcceptableOrUnknown(
          data['idempotency_key']!,
          _idempotencyKeyMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_idempotencyKeyMeta);
    }
    if (data.containsKey('kullanici_id')) {
      context.handle(
        _kullaniciIdMeta,
        kullaniciId.isAcceptableOrUnknown(
          data['kullanici_id']!,
          _kullaniciIdMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_kullaniciIdMeta);
    }
    if (data.containsKey('istek_json')) {
      context.handle(
        _istekJsonMeta,
        istekJson.isAcceptableOrUnknown(data['istek_json']!, _istekJsonMeta),
      );
    } else if (isInserting) {
      context.missing(_istekJsonMeta);
    }
    if (data.containsKey('olusturma_zamani')) {
      context.handle(
        _olusturmaZamaniMeta,
        olusturmaZamani.isAcceptableOrUnknown(
          data['olusturma_zamani']!,
          _olusturmaZamaniMeta,
        ),
      );
    } else if (isInserting) {
      context.missing(_olusturmaZamaniMeta);
    }
    if (data.containsKey('kapatma_zamani')) {
      context.handle(
        _kapatmaZamaniMeta,
        kapatmaZamani.isAcceptableOrUnknown(
          data['kapatma_zamani']!,
          _kapatmaZamaniMeta,
        ),
      );
    }
    return context;
  }

  @override
  Set<GeneratedColumn> get $primaryKey => {idempotencyKey};
  @override
  BekleyenGonderim map(Map<String, dynamic> data, {String? tablePrefix}) {
    final effectivePrefix = tablePrefix != null ? '$tablePrefix.' : '';
    return BekleyenGonderim(
      idempotencyKey: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}idempotency_key'],
      )!,
      kullaniciId: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}kullanici_id'],
      )!,
      istekJson: attachedDatabase.typeMapping.read(
        DriftSqlType.string,
        data['${effectivePrefix}istek_json'],
      )!,
      olusturmaZamani: attachedDatabase.typeMapping.read(
        DriftSqlType.dateTime,
        data['${effectivePrefix}olusturma_zamani'],
      )!,
      kapatmaZamani: attachedDatabase.typeMapping.read(
        DriftSqlType.dateTime,
        data['${effectivePrefix}kapatma_zamani'],
      ),
    );
  }

  @override
  $BekleyenGonderimlerTable createAlias(String alias) {
    return $BekleyenGonderimlerTable(attachedDatabase, alias);
  }
}

class BekleyenGonderim extends DataClass
    implements Insertable<BekleyenGonderim> {
  /// Istegin intent anahtari; yeniden gonderim yeni anahtar uretmez.
  final String idempotencyKey;

  /// Istegi gonderen kullanici; kaydi yalniz o gorur ve sonuclandirir.
  final String kullaniciId;

  /// Gonderilen istek govdesi (JSON), aynen.
  final String istekJson;
  final DateTime olusturmaZamani;

  /// Kullanicinin sonucu beklemeden kapattigi an; satir silinmez.
  final DateTime? kapatmaZamani;
  const BekleyenGonderim({
    required this.idempotencyKey,
    required this.kullaniciId,
    required this.istekJson,
    required this.olusturmaZamani,
    this.kapatmaZamani,
  });
  @override
  Map<String, Expression> toColumns(bool nullToAbsent) {
    final map = <String, Expression>{};
    map['idempotency_key'] = Variable<String>(idempotencyKey);
    map['kullanici_id'] = Variable<String>(kullaniciId);
    map['istek_json'] = Variable<String>(istekJson);
    map['olusturma_zamani'] = Variable<DateTime>(olusturmaZamani);
    if (!nullToAbsent || kapatmaZamani != null) {
      map['kapatma_zamani'] = Variable<DateTime>(kapatmaZamani);
    }
    return map;
  }

  BekleyenGonderimlerCompanion toCompanion(bool nullToAbsent) {
    return BekleyenGonderimlerCompanion(
      idempotencyKey: Value(idempotencyKey),
      kullaniciId: Value(kullaniciId),
      istekJson: Value(istekJson),
      olusturmaZamani: Value(olusturmaZamani),
      kapatmaZamani: kapatmaZamani == null && nullToAbsent
          ? const Value.absent()
          : Value(kapatmaZamani),
    );
  }

  factory BekleyenGonderim.fromJson(
    Map<String, dynamic> json, {
    ValueSerializer? serializer,
  }) {
    serializer ??= driftRuntimeOptions.defaultSerializer;
    return BekleyenGonderim(
      idempotencyKey: serializer.fromJson<String>(json['idempotencyKey']),
      kullaniciId: serializer.fromJson<String>(json['kullaniciId']),
      istekJson: serializer.fromJson<String>(json['istekJson']),
      olusturmaZamani: serializer.fromJson<DateTime>(json['olusturmaZamani']),
      kapatmaZamani: serializer.fromJson<DateTime?>(json['kapatmaZamani']),
    );
  }
  @override
  Map<String, dynamic> toJson({ValueSerializer? serializer}) {
    serializer ??= driftRuntimeOptions.defaultSerializer;
    return <String, dynamic>{
      'idempotencyKey': serializer.toJson<String>(idempotencyKey),
      'kullaniciId': serializer.toJson<String>(kullaniciId),
      'istekJson': serializer.toJson<String>(istekJson),
      'olusturmaZamani': serializer.toJson<DateTime>(olusturmaZamani),
      'kapatmaZamani': serializer.toJson<DateTime?>(kapatmaZamani),
    };
  }

  BekleyenGonderim copyWith({
    String? idempotencyKey,
    String? kullaniciId,
    String? istekJson,
    DateTime? olusturmaZamani,
    Value<DateTime?> kapatmaZamani = const Value.absent(),
  }) => BekleyenGonderim(
    idempotencyKey: idempotencyKey ?? this.idempotencyKey,
    kullaniciId: kullaniciId ?? this.kullaniciId,
    istekJson: istekJson ?? this.istekJson,
    olusturmaZamani: olusturmaZamani ?? this.olusturmaZamani,
    kapatmaZamani: kapatmaZamani.present
        ? kapatmaZamani.value
        : this.kapatmaZamani,
  );
  BekleyenGonderim copyWithCompanion(BekleyenGonderimlerCompanion data) {
    return BekleyenGonderim(
      idempotencyKey: data.idempotencyKey.present
          ? data.idempotencyKey.value
          : this.idempotencyKey,
      kullaniciId: data.kullaniciId.present
          ? data.kullaniciId.value
          : this.kullaniciId,
      istekJson: data.istekJson.present ? data.istekJson.value : this.istekJson,
      olusturmaZamani: data.olusturmaZamani.present
          ? data.olusturmaZamani.value
          : this.olusturmaZamani,
      kapatmaZamani: data.kapatmaZamani.present
          ? data.kapatmaZamani.value
          : this.kapatmaZamani,
    );
  }

  @override
  String toString() {
    return (StringBuffer('BekleyenGonderim(')
          ..write('idempotencyKey: $idempotencyKey, ')
          ..write('kullaniciId: $kullaniciId, ')
          ..write('istekJson: $istekJson, ')
          ..write('olusturmaZamani: $olusturmaZamani, ')
          ..write('kapatmaZamani: $kapatmaZamani')
          ..write(')'))
        .toString();
  }

  @override
  int get hashCode => Object.hash(
    idempotencyKey,
    kullaniciId,
    istekJson,
    olusturmaZamani,
    kapatmaZamani,
  );
  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      (other is BekleyenGonderim &&
          other.idempotencyKey == this.idempotencyKey &&
          other.kullaniciId == this.kullaniciId &&
          other.istekJson == this.istekJson &&
          other.olusturmaZamani == this.olusturmaZamani &&
          other.kapatmaZamani == this.kapatmaZamani);
}

class BekleyenGonderimlerCompanion extends UpdateCompanion<BekleyenGonderim> {
  final Value<String> idempotencyKey;
  final Value<String> kullaniciId;
  final Value<String> istekJson;
  final Value<DateTime> olusturmaZamani;
  final Value<DateTime?> kapatmaZamani;
  final Value<int> rowid;
  const BekleyenGonderimlerCompanion({
    this.idempotencyKey = const Value.absent(),
    this.kullaniciId = const Value.absent(),
    this.istekJson = const Value.absent(),
    this.olusturmaZamani = const Value.absent(),
    this.kapatmaZamani = const Value.absent(),
    this.rowid = const Value.absent(),
  });
  BekleyenGonderimlerCompanion.insert({
    required String idempotencyKey,
    required String kullaniciId,
    required String istekJson,
    required DateTime olusturmaZamani,
    this.kapatmaZamani = const Value.absent(),
    this.rowid = const Value.absent(),
  }) : idempotencyKey = Value(idempotencyKey),
       kullaniciId = Value(kullaniciId),
       istekJson = Value(istekJson),
       olusturmaZamani = Value(olusturmaZamani);
  static Insertable<BekleyenGonderim> custom({
    Expression<String>? idempotencyKey,
    Expression<String>? kullaniciId,
    Expression<String>? istekJson,
    Expression<DateTime>? olusturmaZamani,
    Expression<DateTime>? kapatmaZamani,
    Expression<int>? rowid,
  }) {
    return RawValuesInsertable({
      if (idempotencyKey != null) 'idempotency_key': idempotencyKey,
      if (kullaniciId != null) 'kullanici_id': kullaniciId,
      if (istekJson != null) 'istek_json': istekJson,
      if (olusturmaZamani != null) 'olusturma_zamani': olusturmaZamani,
      if (kapatmaZamani != null) 'kapatma_zamani': kapatmaZamani,
      if (rowid != null) 'rowid': rowid,
    });
  }

  BekleyenGonderimlerCompanion copyWith({
    Value<String>? idempotencyKey,
    Value<String>? kullaniciId,
    Value<String>? istekJson,
    Value<DateTime>? olusturmaZamani,
    Value<DateTime?>? kapatmaZamani,
    Value<int>? rowid,
  }) {
    return BekleyenGonderimlerCompanion(
      idempotencyKey: idempotencyKey ?? this.idempotencyKey,
      kullaniciId: kullaniciId ?? this.kullaniciId,
      istekJson: istekJson ?? this.istekJson,
      olusturmaZamani: olusturmaZamani ?? this.olusturmaZamani,
      kapatmaZamani: kapatmaZamani ?? this.kapatmaZamani,
      rowid: rowid ?? this.rowid,
    );
  }

  @override
  Map<String, Expression> toColumns(bool nullToAbsent) {
    final map = <String, Expression>{};
    if (idempotencyKey.present) {
      map['idempotency_key'] = Variable<String>(idempotencyKey.value);
    }
    if (kullaniciId.present) {
      map['kullanici_id'] = Variable<String>(kullaniciId.value);
    }
    if (istekJson.present) {
      map['istek_json'] = Variable<String>(istekJson.value);
    }
    if (olusturmaZamani.present) {
      map['olusturma_zamani'] = Variable<DateTime>(olusturmaZamani.value);
    }
    if (kapatmaZamani.present) {
      map['kapatma_zamani'] = Variable<DateTime>(kapatmaZamani.value);
    }
    if (rowid.present) {
      map['rowid'] = Variable<int>(rowid.value);
    }
    return map;
  }

  @override
  String toString() {
    return (StringBuffer('BekleyenGonderimlerCompanion(')
          ..write('idempotencyKey: $idempotencyKey, ')
          ..write('kullaniciId: $kullaniciId, ')
          ..write('istekJson: $istekJson, ')
          ..write('olusturmaZamani: $olusturmaZamani, ')
          ..write('kapatmaZamani: $kapatmaZamani, ')
          ..write('rowid: $rowid')
          ..write(')'))
        .toString();
  }
}

abstract class _$TupYerelVeritabani extends GeneratedDatabase {
  _$TupYerelVeritabani(QueryExecutor e) : super(e);
  $TupYerelVeritabaniManager get managers => $TupYerelVeritabaniManager(this);
  late final $YerelProjeksiyonlarTable yerelProjeksiyonlar =
      $YerelProjeksiyonlarTable(this);
  late final $SyncDurumTable syncDurum = $SyncDurumTable(this);
  late final $OutboxZarflariTable outboxZarflari = $OutboxZarflariTable(this);
  late final $BekleyenGonderimlerTable bekleyenGonderimler =
      $BekleyenGonderimlerTable(this);
  late final Index outboxGonderimKuyrugu = Index(
    'outbox_gonderim_kuyrugu',
    'CREATE INDEX IF NOT EXISTS outbox_gonderim_kuyrugu ON outbox_zarflari (tenant_beyani, cihaz_id)',
  );
  late final Index uqBekleyenAcik = Index(
    'uq_bekleyen_acik',
    'CREATE UNIQUE INDEX IF NOT EXISTS uq_bekleyen_acik ON bekleyen_gonderimler (kullanici_id) WHERE kapatma_zamani IS NULL',
  );
  @override
  Iterable<TableInfo<Table, Object?>> get allTables =>
      allSchemaEntities.whereType<TableInfo<Table, Object?>>();
  @override
  List<DatabaseSchemaEntity> get allSchemaEntities => [
    yerelProjeksiyonlar,
    syncDurum,
    outboxZarflari,
    bekleyenGonderimler,
    outboxGonderimKuyrugu,
    uqBekleyenAcik,
  ];
}

typedef $$YerelProjeksiyonlarTableCreateCompanionBuilder =
    YerelProjeksiyonlarCompanion Function({
      required String anahtar,
      required String kaynak,
      required String veriJson,
      Value<DateTime?> sonGuncelleme,
      required BigInt kaynakRevizyon,
      Value<bool> bekleyenYerelEtki,
      Value<int> rowid,
    });
typedef $$YerelProjeksiyonlarTableUpdateCompanionBuilder =
    YerelProjeksiyonlarCompanion Function({
      Value<String> anahtar,
      Value<String> kaynak,
      Value<String> veriJson,
      Value<DateTime?> sonGuncelleme,
      Value<BigInt> kaynakRevizyon,
      Value<bool> bekleyenYerelEtki,
      Value<int> rowid,
    });

class $$YerelProjeksiyonlarTableFilterComposer
    extends Composer<_$TupYerelVeritabani, $YerelProjeksiyonlarTable> {
  $$YerelProjeksiyonlarTableFilterComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  ColumnFilters<String> get anahtar => $composableBuilder(
    column: $table.anahtar,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get kaynak => $composableBuilder(
    column: $table.kaynak,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get veriJson => $composableBuilder(
    column: $table.veriJson,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<DateTime> get sonGuncelleme => $composableBuilder(
    column: $table.sonGuncelleme,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<BigInt> get kaynakRevizyon => $composableBuilder(
    column: $table.kaynakRevizyon,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<bool> get bekleyenYerelEtki => $composableBuilder(
    column: $table.bekleyenYerelEtki,
    builder: (column) => ColumnFilters(column),
  );
}

class $$YerelProjeksiyonlarTableOrderingComposer
    extends Composer<_$TupYerelVeritabani, $YerelProjeksiyonlarTable> {
  $$YerelProjeksiyonlarTableOrderingComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  ColumnOrderings<String> get anahtar => $composableBuilder(
    column: $table.anahtar,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get kaynak => $composableBuilder(
    column: $table.kaynak,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get veriJson => $composableBuilder(
    column: $table.veriJson,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<DateTime> get sonGuncelleme => $composableBuilder(
    column: $table.sonGuncelleme,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<BigInt> get kaynakRevizyon => $composableBuilder(
    column: $table.kaynakRevizyon,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<bool> get bekleyenYerelEtki => $composableBuilder(
    column: $table.bekleyenYerelEtki,
    builder: (column) => ColumnOrderings(column),
  );
}

class $$YerelProjeksiyonlarTableAnnotationComposer
    extends Composer<_$TupYerelVeritabani, $YerelProjeksiyonlarTable> {
  $$YerelProjeksiyonlarTableAnnotationComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  GeneratedColumn<String> get anahtar =>
      $composableBuilder(column: $table.anahtar, builder: (column) => column);

  GeneratedColumn<String> get kaynak =>
      $composableBuilder(column: $table.kaynak, builder: (column) => column);

  GeneratedColumn<String> get veriJson =>
      $composableBuilder(column: $table.veriJson, builder: (column) => column);

  GeneratedColumn<DateTime> get sonGuncelleme => $composableBuilder(
    column: $table.sonGuncelleme,
    builder: (column) => column,
  );

  GeneratedColumn<BigInt> get kaynakRevizyon => $composableBuilder(
    column: $table.kaynakRevizyon,
    builder: (column) => column,
  );

  GeneratedColumn<bool> get bekleyenYerelEtki => $composableBuilder(
    column: $table.bekleyenYerelEtki,
    builder: (column) => column,
  );
}

class $$YerelProjeksiyonlarTableTableManager
    extends
        RootTableManager<
          _$TupYerelVeritabani,
          $YerelProjeksiyonlarTable,
          YerelProjeksiyonlarData,
          $$YerelProjeksiyonlarTableFilterComposer,
          $$YerelProjeksiyonlarTableOrderingComposer,
          $$YerelProjeksiyonlarTableAnnotationComposer,
          $$YerelProjeksiyonlarTableCreateCompanionBuilder,
          $$YerelProjeksiyonlarTableUpdateCompanionBuilder,
          (
            YerelProjeksiyonlarData,
            BaseReferences<
              _$TupYerelVeritabani,
              $YerelProjeksiyonlarTable,
              YerelProjeksiyonlarData
            >,
          ),
          YerelProjeksiyonlarData,
          PrefetchHooks Function()
        > {
  $$YerelProjeksiyonlarTableTableManager(
    _$TupYerelVeritabani db,
    $YerelProjeksiyonlarTable table,
  ) : super(
        TableManagerState(
          db: db,
          table: table,
          createFilteringComposer: () =>
              $$YerelProjeksiyonlarTableFilterComposer($db: db, $table: table),
          createOrderingComposer: () =>
              $$YerelProjeksiyonlarTableOrderingComposer(
                $db: db,
                $table: table,
              ),
          createComputedFieldComposer: () =>
              $$YerelProjeksiyonlarTableAnnotationComposer(
                $db: db,
                $table: table,
              ),
          updateCompanionCallback:
              ({
                Value<String> anahtar = const Value.absent(),
                Value<String> kaynak = const Value.absent(),
                Value<String> veriJson = const Value.absent(),
                Value<DateTime?> sonGuncelleme = const Value.absent(),
                Value<BigInt> kaynakRevizyon = const Value.absent(),
                Value<bool> bekleyenYerelEtki = const Value.absent(),
                Value<int> rowid = const Value.absent(),
              }) => YerelProjeksiyonlarCompanion(
                anahtar: anahtar,
                kaynak: kaynak,
                veriJson: veriJson,
                sonGuncelleme: sonGuncelleme,
                kaynakRevizyon: kaynakRevizyon,
                bekleyenYerelEtki: bekleyenYerelEtki,
                rowid: rowid,
              ),
          createCompanionCallback:
              ({
                required String anahtar,
                required String kaynak,
                required String veriJson,
                Value<DateTime?> sonGuncelleme = const Value.absent(),
                required BigInt kaynakRevizyon,
                Value<bool> bekleyenYerelEtki = const Value.absent(),
                Value<int> rowid = const Value.absent(),
              }) => YerelProjeksiyonlarCompanion.insert(
                anahtar: anahtar,
                kaynak: kaynak,
                veriJson: veriJson,
                sonGuncelleme: sonGuncelleme,
                kaynakRevizyon: kaynakRevizyon,
                bekleyenYerelEtki: bekleyenYerelEtki,
                rowid: rowid,
              ),
          withReferenceMapper: (p0) => p0
              .map(
                (e) => (
                  e.readTable<
                    $YerelProjeksiyonlarTable,
                    YerelProjeksiyonlarData
                  >(table),
                  BaseReferences<
                    _$TupYerelVeritabani,
                    $YerelProjeksiyonlarTable,
                    YerelProjeksiyonlarData
                  >(db, table, e),
                ),
              )
              .toList(),
          prefetchHooksCallback: null,
        ),
      );
}

typedef $$YerelProjeksiyonlarTableProcessedTableManager =
    ProcessedTableManager<
      _$TupYerelVeritabani,
      $YerelProjeksiyonlarTable,
      YerelProjeksiyonlarData,
      $$YerelProjeksiyonlarTableFilterComposer,
      $$YerelProjeksiyonlarTableOrderingComposer,
      $$YerelProjeksiyonlarTableAnnotationComposer,
      $$YerelProjeksiyonlarTableCreateCompanionBuilder,
      $$YerelProjeksiyonlarTableUpdateCompanionBuilder,
      (
        YerelProjeksiyonlarData,
        BaseReferences<
          _$TupYerelVeritabani,
          $YerelProjeksiyonlarTable,
          YerelProjeksiyonlarData
        >,
      ),
      YerelProjeksiyonlarData,
      PrefetchHooks Function()
    >;
typedef $$SyncDurumTableCreateCompanionBuilder =
    SyncDurumCompanion Function({
      required String tenantId,
      required String cihazId,
      Value<BigInt> sonIslenenSira,
      Value<DateTime?> sonSyncZamani,
      Value<int> rowid,
    });
typedef $$SyncDurumTableUpdateCompanionBuilder =
    SyncDurumCompanion Function({
      Value<String> tenantId,
      Value<String> cihazId,
      Value<BigInt> sonIslenenSira,
      Value<DateTime?> sonSyncZamani,
      Value<int> rowid,
    });

class $$SyncDurumTableFilterComposer
    extends Composer<_$TupYerelVeritabani, $SyncDurumTable> {
  $$SyncDurumTableFilterComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  ColumnFilters<String> get tenantId => $composableBuilder(
    column: $table.tenantId,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get cihazId => $composableBuilder(
    column: $table.cihazId,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<BigInt> get sonIslenenSira => $composableBuilder(
    column: $table.sonIslenenSira,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<DateTime> get sonSyncZamani => $composableBuilder(
    column: $table.sonSyncZamani,
    builder: (column) => ColumnFilters(column),
  );
}

class $$SyncDurumTableOrderingComposer
    extends Composer<_$TupYerelVeritabani, $SyncDurumTable> {
  $$SyncDurumTableOrderingComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  ColumnOrderings<String> get tenantId => $composableBuilder(
    column: $table.tenantId,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get cihazId => $composableBuilder(
    column: $table.cihazId,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<BigInt> get sonIslenenSira => $composableBuilder(
    column: $table.sonIslenenSira,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<DateTime> get sonSyncZamani => $composableBuilder(
    column: $table.sonSyncZamani,
    builder: (column) => ColumnOrderings(column),
  );
}

class $$SyncDurumTableAnnotationComposer
    extends Composer<_$TupYerelVeritabani, $SyncDurumTable> {
  $$SyncDurumTableAnnotationComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  GeneratedColumn<String> get tenantId =>
      $composableBuilder(column: $table.tenantId, builder: (column) => column);

  GeneratedColumn<String> get cihazId =>
      $composableBuilder(column: $table.cihazId, builder: (column) => column);

  GeneratedColumn<BigInt> get sonIslenenSira => $composableBuilder(
    column: $table.sonIslenenSira,
    builder: (column) => column,
  );

  GeneratedColumn<DateTime> get sonSyncZamani => $composableBuilder(
    column: $table.sonSyncZamani,
    builder: (column) => column,
  );
}

class $$SyncDurumTableTableManager
    extends
        RootTableManager<
          _$TupYerelVeritabani,
          $SyncDurumTable,
          SyncDurumData,
          $$SyncDurumTableFilterComposer,
          $$SyncDurumTableOrderingComposer,
          $$SyncDurumTableAnnotationComposer,
          $$SyncDurumTableCreateCompanionBuilder,
          $$SyncDurumTableUpdateCompanionBuilder,
          (
            SyncDurumData,
            BaseReferences<
              _$TupYerelVeritabani,
              $SyncDurumTable,
              SyncDurumData
            >,
          ),
          SyncDurumData,
          PrefetchHooks Function()
        > {
  $$SyncDurumTableTableManager(_$TupYerelVeritabani db, $SyncDurumTable table)
    : super(
        TableManagerState(
          db: db,
          table: table,
          createFilteringComposer: () =>
              $$SyncDurumTableFilterComposer($db: db, $table: table),
          createOrderingComposer: () =>
              $$SyncDurumTableOrderingComposer($db: db, $table: table),
          createComputedFieldComposer: () =>
              $$SyncDurumTableAnnotationComposer($db: db, $table: table),
          updateCompanionCallback:
              ({
                Value<String> tenantId = const Value.absent(),
                Value<String> cihazId = const Value.absent(),
                Value<BigInt> sonIslenenSira = const Value.absent(),
                Value<DateTime?> sonSyncZamani = const Value.absent(),
                Value<int> rowid = const Value.absent(),
              }) => SyncDurumCompanion(
                tenantId: tenantId,
                cihazId: cihazId,
                sonIslenenSira: sonIslenenSira,
                sonSyncZamani: sonSyncZamani,
                rowid: rowid,
              ),
          createCompanionCallback:
              ({
                required String tenantId,
                required String cihazId,
                Value<BigInt> sonIslenenSira = const Value.absent(),
                Value<DateTime?> sonSyncZamani = const Value.absent(),
                Value<int> rowid = const Value.absent(),
              }) => SyncDurumCompanion.insert(
                tenantId: tenantId,
                cihazId: cihazId,
                sonIslenenSira: sonIslenenSira,
                sonSyncZamani: sonSyncZamani,
                rowid: rowid,
              ),
          withReferenceMapper: (p0) => p0
              .map(
                (e) => (
                  e.readTable<$SyncDurumTable, SyncDurumData>(table),
                  BaseReferences<
                    _$TupYerelVeritabani,
                    $SyncDurumTable,
                    SyncDurumData
                  >(db, table, e),
                ),
              )
              .toList(),
          prefetchHooksCallback: null,
        ),
      );
}

typedef $$SyncDurumTableProcessedTableManager =
    ProcessedTableManager<
      _$TupYerelVeritabani,
      $SyncDurumTable,
      SyncDurumData,
      $$SyncDurumTableFilterComposer,
      $$SyncDurumTableOrderingComposer,
      $$SyncDurumTableAnnotationComposer,
      $$SyncDurumTableCreateCompanionBuilder,
      $$SyncDurumTableUpdateCompanionBuilder,
      (
        SyncDurumData,
        BaseReferences<_$TupYerelVeritabani, $SyncDurumTable, SyncDurumData>,
      ),
      SyncDurumData,
      PrefetchHooks Function()
    >;
typedef $$OutboxZarflariTableCreateCompanionBuilder =
    OutboxZarflariCompanion Function({
      required String komutId,
      required String idempotencyKey,
      required String tenantBeyani,
      required String actorKullaniciId,
      required String cihazId,
      required BigInt cihazSirasi,
      required String komutTipi,
      required String payloadJson,
      required DateTime olusturmaZamaniClient,
      Value<String?> oncekiKomutId,
      Value<String?> tekrarDenenenKomutId,
      required int zarfRevizyonu,
      required String durum,
      Value<int> denemeSayisi,
      Value<DateTime?> sonDenemeZamani,
      Value<String?> terminalKod,
      Value<String?> terminalMesaj,
      Value<DateTime?> discardZamani,
      required DateTime kayitZamani,
      Value<int> rowid,
    });
typedef $$OutboxZarflariTableUpdateCompanionBuilder =
    OutboxZarflariCompanion Function({
      Value<String> komutId,
      Value<String> idempotencyKey,
      Value<String> tenantBeyani,
      Value<String> actorKullaniciId,
      Value<String> cihazId,
      Value<BigInt> cihazSirasi,
      Value<String> komutTipi,
      Value<String> payloadJson,
      Value<DateTime> olusturmaZamaniClient,
      Value<String?> oncekiKomutId,
      Value<String?> tekrarDenenenKomutId,
      Value<int> zarfRevizyonu,
      Value<String> durum,
      Value<int> denemeSayisi,
      Value<DateTime?> sonDenemeZamani,
      Value<String?> terminalKod,
      Value<String?> terminalMesaj,
      Value<DateTime?> discardZamani,
      Value<DateTime> kayitZamani,
      Value<int> rowid,
    });

class $$OutboxZarflariTableFilterComposer
    extends Composer<_$TupYerelVeritabani, $OutboxZarflariTable> {
  $$OutboxZarflariTableFilterComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  ColumnFilters<String> get komutId => $composableBuilder(
    column: $table.komutId,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get idempotencyKey => $composableBuilder(
    column: $table.idempotencyKey,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get tenantBeyani => $composableBuilder(
    column: $table.tenantBeyani,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get actorKullaniciId => $composableBuilder(
    column: $table.actorKullaniciId,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get cihazId => $composableBuilder(
    column: $table.cihazId,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<BigInt> get cihazSirasi => $composableBuilder(
    column: $table.cihazSirasi,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get komutTipi => $composableBuilder(
    column: $table.komutTipi,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get payloadJson => $composableBuilder(
    column: $table.payloadJson,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<DateTime> get olusturmaZamaniClient => $composableBuilder(
    column: $table.olusturmaZamaniClient,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get oncekiKomutId => $composableBuilder(
    column: $table.oncekiKomutId,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get tekrarDenenenKomutId => $composableBuilder(
    column: $table.tekrarDenenenKomutId,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<int> get zarfRevizyonu => $composableBuilder(
    column: $table.zarfRevizyonu,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get durum => $composableBuilder(
    column: $table.durum,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<int> get denemeSayisi => $composableBuilder(
    column: $table.denemeSayisi,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<DateTime> get sonDenemeZamani => $composableBuilder(
    column: $table.sonDenemeZamani,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get terminalKod => $composableBuilder(
    column: $table.terminalKod,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get terminalMesaj => $composableBuilder(
    column: $table.terminalMesaj,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<DateTime> get discardZamani => $composableBuilder(
    column: $table.discardZamani,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<DateTime> get kayitZamani => $composableBuilder(
    column: $table.kayitZamani,
    builder: (column) => ColumnFilters(column),
  );
}

class $$OutboxZarflariTableOrderingComposer
    extends Composer<_$TupYerelVeritabani, $OutboxZarflariTable> {
  $$OutboxZarflariTableOrderingComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  ColumnOrderings<String> get komutId => $composableBuilder(
    column: $table.komutId,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get idempotencyKey => $composableBuilder(
    column: $table.idempotencyKey,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get tenantBeyani => $composableBuilder(
    column: $table.tenantBeyani,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get actorKullaniciId => $composableBuilder(
    column: $table.actorKullaniciId,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get cihazId => $composableBuilder(
    column: $table.cihazId,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<BigInt> get cihazSirasi => $composableBuilder(
    column: $table.cihazSirasi,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get komutTipi => $composableBuilder(
    column: $table.komutTipi,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get payloadJson => $composableBuilder(
    column: $table.payloadJson,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<DateTime> get olusturmaZamaniClient => $composableBuilder(
    column: $table.olusturmaZamaniClient,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get oncekiKomutId => $composableBuilder(
    column: $table.oncekiKomutId,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get tekrarDenenenKomutId => $composableBuilder(
    column: $table.tekrarDenenenKomutId,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<int> get zarfRevizyonu => $composableBuilder(
    column: $table.zarfRevizyonu,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get durum => $composableBuilder(
    column: $table.durum,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<int> get denemeSayisi => $composableBuilder(
    column: $table.denemeSayisi,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<DateTime> get sonDenemeZamani => $composableBuilder(
    column: $table.sonDenemeZamani,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get terminalKod => $composableBuilder(
    column: $table.terminalKod,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get terminalMesaj => $composableBuilder(
    column: $table.terminalMesaj,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<DateTime> get discardZamani => $composableBuilder(
    column: $table.discardZamani,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<DateTime> get kayitZamani => $composableBuilder(
    column: $table.kayitZamani,
    builder: (column) => ColumnOrderings(column),
  );
}

class $$OutboxZarflariTableAnnotationComposer
    extends Composer<_$TupYerelVeritabani, $OutboxZarflariTable> {
  $$OutboxZarflariTableAnnotationComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  GeneratedColumn<String> get komutId =>
      $composableBuilder(column: $table.komutId, builder: (column) => column);

  GeneratedColumn<String> get idempotencyKey => $composableBuilder(
    column: $table.idempotencyKey,
    builder: (column) => column,
  );

  GeneratedColumn<String> get tenantBeyani => $composableBuilder(
    column: $table.tenantBeyani,
    builder: (column) => column,
  );

  GeneratedColumn<String> get actorKullaniciId => $composableBuilder(
    column: $table.actorKullaniciId,
    builder: (column) => column,
  );

  GeneratedColumn<String> get cihazId =>
      $composableBuilder(column: $table.cihazId, builder: (column) => column);

  GeneratedColumn<BigInt> get cihazSirasi => $composableBuilder(
    column: $table.cihazSirasi,
    builder: (column) => column,
  );

  GeneratedColumn<String> get komutTipi =>
      $composableBuilder(column: $table.komutTipi, builder: (column) => column);

  GeneratedColumn<String> get payloadJson => $composableBuilder(
    column: $table.payloadJson,
    builder: (column) => column,
  );

  GeneratedColumn<DateTime> get olusturmaZamaniClient => $composableBuilder(
    column: $table.olusturmaZamaniClient,
    builder: (column) => column,
  );

  GeneratedColumn<String> get oncekiKomutId => $composableBuilder(
    column: $table.oncekiKomutId,
    builder: (column) => column,
  );

  GeneratedColumn<String> get tekrarDenenenKomutId => $composableBuilder(
    column: $table.tekrarDenenenKomutId,
    builder: (column) => column,
  );

  GeneratedColumn<int> get zarfRevizyonu => $composableBuilder(
    column: $table.zarfRevizyonu,
    builder: (column) => column,
  );

  GeneratedColumn<String> get durum =>
      $composableBuilder(column: $table.durum, builder: (column) => column);

  GeneratedColumn<int> get denemeSayisi => $composableBuilder(
    column: $table.denemeSayisi,
    builder: (column) => column,
  );

  GeneratedColumn<DateTime> get sonDenemeZamani => $composableBuilder(
    column: $table.sonDenemeZamani,
    builder: (column) => column,
  );

  GeneratedColumn<String> get terminalKod => $composableBuilder(
    column: $table.terminalKod,
    builder: (column) => column,
  );

  GeneratedColumn<String> get terminalMesaj => $composableBuilder(
    column: $table.terminalMesaj,
    builder: (column) => column,
  );

  GeneratedColumn<DateTime> get discardZamani => $composableBuilder(
    column: $table.discardZamani,
    builder: (column) => column,
  );

  GeneratedColumn<DateTime> get kayitZamani => $composableBuilder(
    column: $table.kayitZamani,
    builder: (column) => column,
  );
}

class $$OutboxZarflariTableTableManager
    extends
        RootTableManager<
          _$TupYerelVeritabani,
          $OutboxZarflariTable,
          OutboxZarfiSatir,
          $$OutboxZarflariTableFilterComposer,
          $$OutboxZarflariTableOrderingComposer,
          $$OutboxZarflariTableAnnotationComposer,
          $$OutboxZarflariTableCreateCompanionBuilder,
          $$OutboxZarflariTableUpdateCompanionBuilder,
          (
            OutboxZarfiSatir,
            BaseReferences<
              _$TupYerelVeritabani,
              $OutboxZarflariTable,
              OutboxZarfiSatir
            >,
          ),
          OutboxZarfiSatir,
          PrefetchHooks Function()
        > {
  $$OutboxZarflariTableTableManager(
    _$TupYerelVeritabani db,
    $OutboxZarflariTable table,
  ) : super(
        TableManagerState(
          db: db,
          table: table,
          createFilteringComposer: () =>
              $$OutboxZarflariTableFilterComposer($db: db, $table: table),
          createOrderingComposer: () =>
              $$OutboxZarflariTableOrderingComposer($db: db, $table: table),
          createComputedFieldComposer: () =>
              $$OutboxZarflariTableAnnotationComposer($db: db, $table: table),
          updateCompanionCallback:
              ({
                Value<String> komutId = const Value.absent(),
                Value<String> idempotencyKey = const Value.absent(),
                Value<String> tenantBeyani = const Value.absent(),
                Value<String> actorKullaniciId = const Value.absent(),
                Value<String> cihazId = const Value.absent(),
                Value<BigInt> cihazSirasi = const Value.absent(),
                Value<String> komutTipi = const Value.absent(),
                Value<String> payloadJson = const Value.absent(),
                Value<DateTime> olusturmaZamaniClient = const Value.absent(),
                Value<String?> oncekiKomutId = const Value.absent(),
                Value<String?> tekrarDenenenKomutId = const Value.absent(),
                Value<int> zarfRevizyonu = const Value.absent(),
                Value<String> durum = const Value.absent(),
                Value<int> denemeSayisi = const Value.absent(),
                Value<DateTime?> sonDenemeZamani = const Value.absent(),
                Value<String?> terminalKod = const Value.absent(),
                Value<String?> terminalMesaj = const Value.absent(),
                Value<DateTime?> discardZamani = const Value.absent(),
                Value<DateTime> kayitZamani = const Value.absent(),
                Value<int> rowid = const Value.absent(),
              }) => OutboxZarflariCompanion(
                komutId: komutId,
                idempotencyKey: idempotencyKey,
                tenantBeyani: tenantBeyani,
                actorKullaniciId: actorKullaniciId,
                cihazId: cihazId,
                cihazSirasi: cihazSirasi,
                komutTipi: komutTipi,
                payloadJson: payloadJson,
                olusturmaZamaniClient: olusturmaZamaniClient,
                oncekiKomutId: oncekiKomutId,
                tekrarDenenenKomutId: tekrarDenenenKomutId,
                zarfRevizyonu: zarfRevizyonu,
                durum: durum,
                denemeSayisi: denemeSayisi,
                sonDenemeZamani: sonDenemeZamani,
                terminalKod: terminalKod,
                terminalMesaj: terminalMesaj,
                discardZamani: discardZamani,
                kayitZamani: kayitZamani,
                rowid: rowid,
              ),
          createCompanionCallback:
              ({
                required String komutId,
                required String idempotencyKey,
                required String tenantBeyani,
                required String actorKullaniciId,
                required String cihazId,
                required BigInt cihazSirasi,
                required String komutTipi,
                required String payloadJson,
                required DateTime olusturmaZamaniClient,
                Value<String?> oncekiKomutId = const Value.absent(),
                Value<String?> tekrarDenenenKomutId = const Value.absent(),
                required int zarfRevizyonu,
                required String durum,
                Value<int> denemeSayisi = const Value.absent(),
                Value<DateTime?> sonDenemeZamani = const Value.absent(),
                Value<String?> terminalKod = const Value.absent(),
                Value<String?> terminalMesaj = const Value.absent(),
                Value<DateTime?> discardZamani = const Value.absent(),
                required DateTime kayitZamani,
                Value<int> rowid = const Value.absent(),
              }) => OutboxZarflariCompanion.insert(
                komutId: komutId,
                idempotencyKey: idempotencyKey,
                tenantBeyani: tenantBeyani,
                actorKullaniciId: actorKullaniciId,
                cihazId: cihazId,
                cihazSirasi: cihazSirasi,
                komutTipi: komutTipi,
                payloadJson: payloadJson,
                olusturmaZamaniClient: olusturmaZamaniClient,
                oncekiKomutId: oncekiKomutId,
                tekrarDenenenKomutId: tekrarDenenenKomutId,
                zarfRevizyonu: zarfRevizyonu,
                durum: durum,
                denemeSayisi: denemeSayisi,
                sonDenemeZamani: sonDenemeZamani,
                terminalKod: terminalKod,
                terminalMesaj: terminalMesaj,
                discardZamani: discardZamani,
                kayitZamani: kayitZamani,
                rowid: rowid,
              ),
          withReferenceMapper: (p0) => p0
              .map(
                (e) => (
                  e.readTable<$OutboxZarflariTable, OutboxZarfiSatir>(table),
                  BaseReferences<
                    _$TupYerelVeritabani,
                    $OutboxZarflariTable,
                    OutboxZarfiSatir
                  >(db, table, e),
                ),
              )
              .toList(),
          prefetchHooksCallback: null,
        ),
      );
}

typedef $$OutboxZarflariTableProcessedTableManager =
    ProcessedTableManager<
      _$TupYerelVeritabani,
      $OutboxZarflariTable,
      OutboxZarfiSatir,
      $$OutboxZarflariTableFilterComposer,
      $$OutboxZarflariTableOrderingComposer,
      $$OutboxZarflariTableAnnotationComposer,
      $$OutboxZarflariTableCreateCompanionBuilder,
      $$OutboxZarflariTableUpdateCompanionBuilder,
      (
        OutboxZarfiSatir,
        BaseReferences<
          _$TupYerelVeritabani,
          $OutboxZarflariTable,
          OutboxZarfiSatir
        >,
      ),
      OutboxZarfiSatir,
      PrefetchHooks Function()
    >;
typedef $$BekleyenGonderimlerTableCreateCompanionBuilder =
    BekleyenGonderimlerCompanion Function({
      required String idempotencyKey,
      required String kullaniciId,
      required String istekJson,
      required DateTime olusturmaZamani,
      Value<DateTime?> kapatmaZamani,
      Value<int> rowid,
    });
typedef $$BekleyenGonderimlerTableUpdateCompanionBuilder =
    BekleyenGonderimlerCompanion Function({
      Value<String> idempotencyKey,
      Value<String> kullaniciId,
      Value<String> istekJson,
      Value<DateTime> olusturmaZamani,
      Value<DateTime?> kapatmaZamani,
      Value<int> rowid,
    });

class $$BekleyenGonderimlerTableFilterComposer
    extends Composer<_$TupYerelVeritabani, $BekleyenGonderimlerTable> {
  $$BekleyenGonderimlerTableFilterComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  ColumnFilters<String> get idempotencyKey => $composableBuilder(
    column: $table.idempotencyKey,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get kullaniciId => $composableBuilder(
    column: $table.kullaniciId,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<String> get istekJson => $composableBuilder(
    column: $table.istekJson,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<DateTime> get olusturmaZamani => $composableBuilder(
    column: $table.olusturmaZamani,
    builder: (column) => ColumnFilters(column),
  );

  ColumnFilters<DateTime> get kapatmaZamani => $composableBuilder(
    column: $table.kapatmaZamani,
    builder: (column) => ColumnFilters(column),
  );
}

class $$BekleyenGonderimlerTableOrderingComposer
    extends Composer<_$TupYerelVeritabani, $BekleyenGonderimlerTable> {
  $$BekleyenGonderimlerTableOrderingComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  ColumnOrderings<String> get idempotencyKey => $composableBuilder(
    column: $table.idempotencyKey,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get kullaniciId => $composableBuilder(
    column: $table.kullaniciId,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<String> get istekJson => $composableBuilder(
    column: $table.istekJson,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<DateTime> get olusturmaZamani => $composableBuilder(
    column: $table.olusturmaZamani,
    builder: (column) => ColumnOrderings(column),
  );

  ColumnOrderings<DateTime> get kapatmaZamani => $composableBuilder(
    column: $table.kapatmaZamani,
    builder: (column) => ColumnOrderings(column),
  );
}

class $$BekleyenGonderimlerTableAnnotationComposer
    extends Composer<_$TupYerelVeritabani, $BekleyenGonderimlerTable> {
  $$BekleyenGonderimlerTableAnnotationComposer({
    required super.$db,
    required super.$table,
    super.joinBuilder,
    super.$addJoinBuilderToRootComposer,
    super.$removeJoinBuilderFromRootComposer,
  });
  GeneratedColumn<String> get idempotencyKey => $composableBuilder(
    column: $table.idempotencyKey,
    builder: (column) => column,
  );

  GeneratedColumn<String> get kullaniciId => $composableBuilder(
    column: $table.kullaniciId,
    builder: (column) => column,
  );

  GeneratedColumn<String> get istekJson =>
      $composableBuilder(column: $table.istekJson, builder: (column) => column);

  GeneratedColumn<DateTime> get olusturmaZamani => $composableBuilder(
    column: $table.olusturmaZamani,
    builder: (column) => column,
  );

  GeneratedColumn<DateTime> get kapatmaZamani => $composableBuilder(
    column: $table.kapatmaZamani,
    builder: (column) => column,
  );
}

class $$BekleyenGonderimlerTableTableManager
    extends
        RootTableManager<
          _$TupYerelVeritabani,
          $BekleyenGonderimlerTable,
          BekleyenGonderim,
          $$BekleyenGonderimlerTableFilterComposer,
          $$BekleyenGonderimlerTableOrderingComposer,
          $$BekleyenGonderimlerTableAnnotationComposer,
          $$BekleyenGonderimlerTableCreateCompanionBuilder,
          $$BekleyenGonderimlerTableUpdateCompanionBuilder,
          (
            BekleyenGonderim,
            BaseReferences<
              _$TupYerelVeritabani,
              $BekleyenGonderimlerTable,
              BekleyenGonderim
            >,
          ),
          BekleyenGonderim,
          PrefetchHooks Function()
        > {
  $$BekleyenGonderimlerTableTableManager(
    _$TupYerelVeritabani db,
    $BekleyenGonderimlerTable table,
  ) : super(
        TableManagerState(
          db: db,
          table: table,
          createFilteringComposer: () =>
              $$BekleyenGonderimlerTableFilterComposer($db: db, $table: table),
          createOrderingComposer: () =>
              $$BekleyenGonderimlerTableOrderingComposer(
                $db: db,
                $table: table,
              ),
          createComputedFieldComposer: () =>
              $$BekleyenGonderimlerTableAnnotationComposer(
                $db: db,
                $table: table,
              ),
          updateCompanionCallback:
              ({
                Value<String> idempotencyKey = const Value.absent(),
                Value<String> kullaniciId = const Value.absent(),
                Value<String> istekJson = const Value.absent(),
                Value<DateTime> olusturmaZamani = const Value.absent(),
                Value<DateTime?> kapatmaZamani = const Value.absent(),
                Value<int> rowid = const Value.absent(),
              }) => BekleyenGonderimlerCompanion(
                idempotencyKey: idempotencyKey,
                kullaniciId: kullaniciId,
                istekJson: istekJson,
                olusturmaZamani: olusturmaZamani,
                kapatmaZamani: kapatmaZamani,
                rowid: rowid,
              ),
          createCompanionCallback:
              ({
                required String idempotencyKey,
                required String kullaniciId,
                required String istekJson,
                required DateTime olusturmaZamani,
                Value<DateTime?> kapatmaZamani = const Value.absent(),
                Value<int> rowid = const Value.absent(),
              }) => BekleyenGonderimlerCompanion.insert(
                idempotencyKey: idempotencyKey,
                kullaniciId: kullaniciId,
                istekJson: istekJson,
                olusturmaZamani: olusturmaZamani,
                kapatmaZamani: kapatmaZamani,
                rowid: rowid,
              ),
          withReferenceMapper: (p0) => p0
              .map(
                (e) => (
                  e.readTable<$BekleyenGonderimlerTable, BekleyenGonderim>(
                    table,
                  ),
                  BaseReferences<
                    _$TupYerelVeritabani,
                    $BekleyenGonderimlerTable,
                    BekleyenGonderim
                  >(db, table, e),
                ),
              )
              .toList(),
          prefetchHooksCallback: null,
        ),
      );
}

typedef $$BekleyenGonderimlerTableProcessedTableManager =
    ProcessedTableManager<
      _$TupYerelVeritabani,
      $BekleyenGonderimlerTable,
      BekleyenGonderim,
      $$BekleyenGonderimlerTableFilterComposer,
      $$BekleyenGonderimlerTableOrderingComposer,
      $$BekleyenGonderimlerTableAnnotationComposer,
      $$BekleyenGonderimlerTableCreateCompanionBuilder,
      $$BekleyenGonderimlerTableUpdateCompanionBuilder,
      (
        BekleyenGonderim,
        BaseReferences<
          _$TupYerelVeritabani,
          $BekleyenGonderimlerTable,
          BekleyenGonderim
        >,
      ),
      BekleyenGonderim,
      PrefetchHooks Function()
    >;

class $TupYerelVeritabaniManager {
  final _$TupYerelVeritabani _db;
  $TupYerelVeritabaniManager(this._db);
  $$YerelProjeksiyonlarTableTableManager get yerelProjeksiyonlar =>
      $$YerelProjeksiyonlarTableTableManager(_db, _db.yerelProjeksiyonlar);
  $$SyncDurumTableTableManager get syncDurum =>
      $$SyncDurumTableTableManager(_db, _db.syncDurum);
  $$OutboxZarflariTableTableManager get outboxZarflari =>
      $$OutboxZarflariTableTableManager(_db, _db.outboxZarflari);
  $$BekleyenGonderimlerTableTableManager get bekleyenGonderimler =>
      $$BekleyenGonderimlerTableTableManager(_db, _db.bekleyenGonderimler);
}
