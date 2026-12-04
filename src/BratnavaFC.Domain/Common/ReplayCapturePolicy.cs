namespace BratnavaFC.Domain.Common;

/// <summary>Patotas autorizadas a gerar pedidos para o gravador de câmeras.</summary>
public static class ReplayCapturePolicy
{
    public static readonly Guid Bratnava = Guid.Parse("3f401edf-d309-4bae-97d8-28eae0da7a8a");
    public static readonly Guid Kanelada = Guid.Parse("395f78ee-20ed-4e5d-a7a7-81ab76684946");

    public static bool IsEnabled(Guid groupId) => groupId == Bratnava || groupId == Kanelada;
}
