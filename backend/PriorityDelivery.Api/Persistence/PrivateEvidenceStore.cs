using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;

namespace PriorityDelivery.Api.Persistence;

public interface IPrivateEvidenceStore
{
    Guid Store(byte[] content);
    Task<byte[]> Read(Guid id, CancellationToken cancellationToken);
}
// Almacenamiento privado bytea: mismo commit y mismo respaldo que los metadatos.
// No sirve archivos estáticos ni expone una ruta física a consumidores.
public sealed class DatabaseEvidenceStore(AppDbContext db) : IPrivateEvidenceStore
{
    public Guid Store(byte[] content)
    {
        var blob = new EvidenceBlob { Content = content }; db.EvidenceBlobs.Add(blob); return blob.Id;
    }
    public async Task<byte[]> Read(Guid id, CancellationToken cancellationToken) =>
        await db.EvidenceBlobs.Where(x => x.Id == id).Select(x => x.Content).SingleOrDefaultAsync(cancellationToken) ?? throw new KeyNotFoundException();
}
