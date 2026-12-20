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
  @override
  List<GeneratedColumn> get $columns => [
    anahtar,
    kaynak,
    veriJson,
    sonGuncelleme,
    kaynakRevizyon,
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
  const YerelProjeksiyonlarData({
    required this.anahtar,
    required this.kaynak,
    required this.veriJson,
    this.sonGuncelleme,
    required this.kaynakRevizyon,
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
    };
  }

  YerelProjeksiyonlarData copyWith({
    String? anahtar,
    String? kaynak,
    String? veriJson,
    Value<DateTime?> sonGuncelleme = const Value.absent(),
    BigInt? kaynakRevizyon,
  }) => YerelProjeksiyonlarData(
    anahtar: anahtar ?? this.anahtar,
    kaynak: kaynak ?? this.kaynak,
    veriJson: veriJson ?? this.veriJson,
    sonGuncelleme: sonGuncelleme.present
        ? sonGuncelleme.value
        : this.sonGuncelleme,
    kaynakRevizyon: kaynakRevizyon ?? this.kaynakRevizyon,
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
    );
  }

  @override
  String toString() {
    return (StringBuffer('YerelProjeksiyonlarData(')
          ..write('anahtar: $anahtar, ')
          ..write('kaynak: $kaynak, ')
          ..write('veriJson: $veriJson, ')
          ..write('sonGuncelleme: $sonGuncelleme, ')
          ..write('kaynakRevizyon: $kaynakRevizyon')
          ..write(')'))
        .toString();
  }

  @override
  int get hashCode =>
      Object.hash(anahtar, kaynak, veriJson, sonGuncelleme, kaynakRevizyon);
  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      (other is YerelProjeksiyonlarData &&
          other.anahtar == this.anahtar &&
          other.kaynak == this.kaynak &&
          other.veriJson == this.veriJson &&
          other.sonGuncelleme == this.sonGuncelleme &&
          other.kaynakRevizyon == this.kaynakRevizyon);
}

class YerelProjeksiyonlarCompanion
    extends UpdateCompanion<YerelProjeksiyonlarData> {
  final Value<String> anahtar;
  final Value<String> kaynak;
  final Value<String> veriJson;
  final Value<DateTime?> sonGuncelleme;
  final Value<BigInt> kaynakRevizyon;
  final Value<int> rowid;
  const YerelProjeksiyonlarCompanion({
    this.anahtar = const Value.absent(),
    this.kaynak = const Value.absent(),
    this.veriJson = const Value.absent(),
    this.sonGuncelleme = const Value.absent(),
    this.kaynakRevizyon = const Value.absent(),
    this.rowid = const Value.absent(),
  });
  YerelProjeksiyonlarCompanion.insert({
    required String anahtar,
    required String kaynak,
    required String veriJson,
    this.sonGuncelleme = const Value.absent(),
    required BigInt kaynakRevizyon,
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
    Expression<int>? rowid,
  }) {
    return RawValuesInsertable({
      if (anahtar != null) 'anahtar': anahtar,
      if (kaynak != null) 'kaynak': kaynak,
      if (veriJson != null) 'veri_json': veriJson,
      if (sonGuncelleme != null) 'son_guncelleme': sonGuncelleme,
      if (kaynakRevizyon != null) 'kaynak_revizyon': kaynakRevizyon,
      if (rowid != null) 'rowid': rowid,
    });
  }

  YerelProjeksiyonlarCompanion copyWith({
    Value<String>? anahtar,
    Value<String>? kaynak,
    Value<String>? veriJson,
    Value<DateTime?>? sonGuncelleme,
    Value<BigInt>? kaynakRevizyon,
    Value<int>? rowid,
  }) {
    return YerelProjeksiyonlarCompanion(
      anahtar: anahtar ?? this.anahtar,
      kaynak: kaynak ?? this.kaynak,
      veriJson: veriJson ?? this.veriJson,
      sonGuncelleme: sonGuncelleme ?? this.sonGuncelleme,
      kaynakRevizyon: kaynakRevizyon ?? this.kaynakRevizyon,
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

abstract class _$TupYerelVeritabani extends GeneratedDatabase {
  _$TupYerelVeritabani(QueryExecutor e) : super(e);
  $TupYerelVeritabaniManager get managers => $TupYerelVeritabaniManager(this);
  late final $YerelProjeksiyonlarTable yerelProjeksiyonlar =
      $YerelProjeksiyonlarTable(this);
  late final $SyncDurumTable syncDurum = $SyncDurumTable(this);
  @override
  Iterable<TableInfo<Table, Object?>> get allTables =>
      allSchemaEntities.whereType<TableInfo<Table, Object?>>();
  @override
  List<DatabaseSchemaEntity> get allSchemaEntities => [
    yerelProjeksiyonlar,
    syncDurum,
  ];
}

typedef $$YerelProjeksiyonlarTableCreateCompanionBuilder =
    YerelProjeksiyonlarCompanion Function({
      required String anahtar,
      required String kaynak,
      required String veriJson,
      Value<DateTime?> sonGuncelleme,
      required BigInt kaynakRevizyon,
      Value<int> rowid,
    });
typedef $$YerelProjeksiyonlarTableUpdateCompanionBuilder =
    YerelProjeksiyonlarCompanion Function({
      Value<String> anahtar,
      Value<String> kaynak,
      Value<String> veriJson,
      Value<DateTime?> sonGuncelleme,
      Value<BigInt> kaynakRevizyon,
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
                Value<int> rowid = const Value.absent(),
              }) => YerelProjeksiyonlarCompanion(
                anahtar: anahtar,
                kaynak: kaynak,
                veriJson: veriJson,
                sonGuncelleme: sonGuncelleme,
                kaynakRevizyon: kaynakRevizyon,
                rowid: rowid,
              ),
          createCompanionCallback:
              ({
                required String anahtar,
                required String kaynak,
                required String veriJson,
                Value<DateTime?> sonGuncelleme = const Value.absent(),
                required BigInt kaynakRevizyon,
                Value<int> rowid = const Value.absent(),
              }) => YerelProjeksiyonlarCompanion.insert(
                anahtar: anahtar,
                kaynak: kaynak,
                veriJson: veriJson,
                sonGuncelleme: sonGuncelleme,
                kaynakRevizyon: kaynakRevizyon,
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

class $TupYerelVeritabaniManager {
  final _$TupYerelVeritabani _db;
  $TupYerelVeritabaniManager(this._db);
  $$YerelProjeksiyonlarTableTableManager get yerelProjeksiyonlar =>
      $$YerelProjeksiyonlarTableTableManager(_db, _db.yerelProjeksiyonlar);
  $$SyncDurumTableTableManager get syncDurum =>
      $$SyncDurumTableTableManager(_db, _db.syncDurum);
}
