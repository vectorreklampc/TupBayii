namespace TupBayiProje.Moduller.TenantOperations.Domain;

// SOT-OPS-004 / TBP-89: urun turu kapali kumedir; DB'de enum adi varchar olarak
// tutulur (DepoTuru kalibi). Tup turunde urun tup urunudur ve SOT-CYL-001'in
// sahibi oldugu tup turu kaydina ileride mantiksal referans baglar — silindir
// turu registry'si henuz tanimli degil (TBP-106+), bu yuzden referans alani
// bu surumde tasimiyor.
public enum UrunTuru
{
    // Tup urunu (FULL/EMPTY ayrimi Inventory'nin konusudur; bu kayit katalogdur).
    Tup,
    // Tup disi satis kalemi (aksesuar, malzeme vb.).
    Diger,
}
