namespace TupBayiProje.Moduller.Inventory.Domain;

// INV-STK-002: dolu ve bos tup stoklari ayri durumlardir; biri digerinin
// turevi degildir. Defter ve projection kayitlari bu kapali kumenin tek
// degerini tasir.
public enum StokDurumu
{
    Dolu = 1,
    Bos = 2,
}
