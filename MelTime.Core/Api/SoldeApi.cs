namespace MelTime.Core.Api;

/// <summary>
/// Bilan des heures sur une periode glissante de 52 semaines.
///
/// Deux references coexistent, et elles ne mesurent pas la meme chose :
///
///   - le seuil legal de 35 h par semaine : tout ce qui le depasse constitue
///     une heure supplementaire. Un contrat de 36 h 45 produit donc 1 h 45
///     d'heures supplementaires chaque semaine, mecaniquement ;
///   - le contrat du client : les heures manquantes mesurent ce qui n'a pas
///     ete fait par rapport a lui.
///
/// Les deux se cumulent separement : une semaine de deficit ne retire rien
/// aux heures supplementaires des autres semaines.
/// </summary>
public sealed class SoldeApi
{
    /// <summary>Nombre de semaines couvertes par le calcul.</summary>
    public int Semaines { get; set; }

    /// <summary>Cumul des heures faites au-dela de 35 h, par exemple « 91:00 ».</summary>
    public string Supplementaires { get; set; } = "00:00";

    /// <summary>Cumul des heures manquantes par rapport au contrat, par exemple « 05:00 ».</summary>
    public string Manquantes { get; set; } = "00:00";

    /// <summary>Total des heures travaillees sur la periode, pour le calcul des salaires.</summary>
    public string TotalTravaille { get; set; } = "00:00";

    /// <summary>Heures de solidarite sur la periode.</summary>
    public string Solidarite { get; set; } = "00:00";

    /// <summary>Heures de ferie chome comprises dans la periode.</summary>
    public string Ferie { get; set; } = "00:00";

    /// <summary>Heures de conge paye comprises dans la periode.</summary>
    public string CongePaye { get; set; } = "00:00";
    /// <summary>Heures d arret maladie prises en charge sur la periode.</summary>
    public string MaladiePayee { get; set; } = "00:00";

    /// <summary>
    /// Equivalent en heures non majorees sur la periode : les heures
    /// supplementaires comptent 1,10 ou 1,25, celles du dimanche 1,50.
    /// Multiplie par le taux horaire, il donne le salaire majore.
    /// </summary>
    public string HeuresMajorees { get; set; } = "0.00";

    /// <summary>Heures supplementaires majorees de 10 % sur la periode.</summary>
    public string SupDix { get; set; } = "00:00";

    /// <summary>Heures supplementaires majorees de 25 % sur la periode.</summary>
    public string SupVingtCinq { get; set; } = "00:00";

    /// <summary>Heures du dimanche majorees de 50 % sur la periode.</summary>
    public string Dimanche { get; set; } = "00:00";

    /// <summary>Jours de conges payes pris sur la periode d'acquisition en cours (1er juin - 31 mai).</summary>
    public int CongesPris { get; set; }

    /// <summary>
    /// Jours acquis depuis le 1er juin : 2,5 par mois entier, plafonnes a 25.
    /// Peut etre un demi-jour (17,5 par exemple).
    /// </summary>
    public double CongesAcquis { get; set; } = 25;

    /// <summary>Jours d'arret maladie sur la periode.</summary>
    public int JoursMaladie { get; set; }
}
