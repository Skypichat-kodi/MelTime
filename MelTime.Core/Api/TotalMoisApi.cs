namespace MelTime.Core.Api;

/// <summary>
/// Total des heures d'un mois civil, calcule par le serveur.
/// Une semaine ISO pouvant chevaucher deux mois, ce total ne peut pas
/// etre obtenu en additionnant simplement les semaines affichees.
/// </summary>
public sealed class TotalMoisApi
{
    public int Annee { get; set; }

    public int Mois { get; set; }

    /// <summary>Total mis en forme, par exemple « 151:30 ».</summary>
    public string TotalTravaille { get; set; } = "00:00";

    /// <summary>Heures de solidarite comprises dans le total du mois.</summary>
    public string Solidarite { get; set; } = "00:00";

    /// <summary>Heures de ferie chome comprises dans la periode.</summary>
    public string Ferie { get; set; } = "00:00";

    /// <summary>Heures de conge paye comprises dans la periode.</summary>
    public string CongePaye { get; set; } = "00:00";
    /// <summary>Heures d arret maladie prises en charge sur la periode.</summary>
    public string MaladiePayee { get; set; } = "00:00";

    /// <summary>Heures faites au-dela de 35 h pendant le mois.</summary>
    public string Supplementaires { get; set; } = "00:00";

    /// <summary>Heures manquantes par rapport au contrat pendant le mois.</summary>
    public string Manquantes { get; set; } = "00:00";

    /// <summary>
    /// Equivalent en heures non majorees sur le mois : les majorations des
    /// heures supplementaires et du dimanche y sont integrees.
    /// </summary>
    public string HeuresMajorees { get; set; } = "0.00";

    /// <summary>Heures supplementaires majorees de 10 % pendant le mois.</summary>
    public string SupDix { get; set; } = "00:00";

    /// <summary>Heures supplementaires majorees de 25 % pendant le mois.</summary>
    public string SupVingtCinq { get; set; } = "00:00";

    /// <summary>Heures du dimanche majorees de 50 % pendant le mois.</summary>
    public string Dimanche { get; set; } = "00:00";
}
