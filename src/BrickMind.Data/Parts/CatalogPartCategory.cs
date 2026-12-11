namespace BrickMind.Data.Parts;

/// <summary>Categoria dei pezzi del catalogo Rebrickable, es. <c>Bricks</c>, <c>Plates</c>.</summary>
public sealed class CatalogPartCategory
{
    public const int NameMaxLength = 200;

    // Richiesto da EF Core.
    private CatalogPartCategory()
    {
    }

    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public static CatalogPartCategory Create(int id) => new() { Id = id };

    public void Update(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = CatalogPart.Truncate(name.Trim(), NameMaxLength);
    }
}
