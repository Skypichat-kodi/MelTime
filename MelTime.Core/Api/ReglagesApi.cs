namespace MelTime.Core.Api;

/// <summary>
/// Reglages personnels du client. Ils restent sur son compte, dans sa propre
/// base, et ne sont jamais visibles par un autre client.
/// </summary>
public sealed class ReglagesApi
{
    /// <summary>Salaire brut mensuel, en euros.</summary>
    public decimal? SalaireBrut { get; set; }

    /// <summary>Salaire net mensuel, en euros.</summary>
    public decimal? SalaireNet { get; set; }

    /// <summary>
    /// Jours de carence en cas d'arret maladie : delai pendant lequel le
    /// salaire n'est pas maintenu. Trois jours en France.
    /// </summary>
    public CarenceMaladie Carence { get; set; } = CarenceMaladie.Toujours;
}

/// <summary>Quand appliquer les jours de carence.</summary>
public enum CarenceMaladie
{
    /// <summary>Aucune carence : le salaire est maintenu des le premier jour.</summary>
    Jamais = 0,

    /// <summary>Trois jours non payes au debut de chaque arret.</summary>
    Toujours = 1,

    /// <summary>Trois jours non payes une seule fois par annee civile.</summary>
    UneFoisParAn = 2
}
