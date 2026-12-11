namespace TupBayiProje.Moduller.Identity.Sozlesmeler;

// Control-plane yetki kaniti: operator token'i tenant baglami uretmez ve DogrulanmisOturum
// yerine gecmez. Constructor internal'dir; yalniz Identity.Altyapi uretebilir.
public sealed record DogrulanmisOperator
{
    internal DogrulanmisOperator(Guid operatorId, Guid oturumId, DateTimeOffset sonaErmeZamani)
    {
        OperatorId = operatorId;
        OturumId = oturumId;
        SonaErmeZamani = sonaErmeZamani;
    }

    public Guid OperatorId { get; }

    public Guid OturumId { get; }

    public DateTimeOffset SonaErmeZamani { get; }
}
