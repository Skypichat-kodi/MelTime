namespace MelTime.Core.Agenda;

/// <summary>
/// Reference mensuelle de la paie.
///
/// Un salarie est paye sur douze mois egaux, quelle que soit la duree reelle
/// du mois : la mensualisation ramene la duree hebdomadaire legale de 35 h
/// sur une annee, puis la repartit sur douze mois.
///
///     35 x 52 / 12 = 151,67 h par mois
///
/// C'est sur cette quantite que se calcule le taux horaire a partir du
/// salaire mensuel : un brut de 1 867,02 EUR correspond a 12,31 EUR de
/// l'heure. Le contrat du client n'entre pas dans ce calcul, pas plus qu'il
/// n'entre dans celui des majorations.
/// </summary>
public static class Mensualisation
{
    /// <summary>Heures legales par semaine.</summary>
    public const double HeuresParSemaine = 35.0;

    /// <summary>Semaines retenues pour le calcul annuel.</summary>
    public const double SemainesParAn = 52.0;

    /// <summary>Mois de l'annee.</summary>
    public const double MoisParAn = 12.0;

    /// <summary>Volume horaire mensuel de reference, soit 151,67 h.</summary>
    public const double Heures = HeuresParSemaine * SemainesParAn / MoisParAn;

    /// <summary>
    /// Taux horaire obtenu en divisant un salaire mensuel par le volume de
    /// reference. Zero si le montant n'est pas renseigne.
    /// </summary>
    public static decimal? TauxHoraire(decimal? salaireMensuel) =>
        salaireMensuel is > 0
            ? salaireMensuel.Value / (decimal)Heures
            : null;
}
