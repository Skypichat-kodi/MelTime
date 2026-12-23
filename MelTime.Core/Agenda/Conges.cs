namespace MelTime.Core.Agenda;

/// <summary>
/// Conges payes : la periode d'acquisition va du 1er juin au 31 mai.
///
/// Le salarie acquiert 2,5 jours par mois de travail, dans la limite de 25 jours
/// pour une periode complete. Le mois en cours n'est compte qu'une fois termine.
/// </summary>
public static class Conges
{
    /// <summary>Jours acquis par mois de travail.</summary>
    public const double JoursParMois = 2.5;

    /// <summary>Plafond d'une periode complete.</summary>
    public const double Plafond = 25.0;

    /// <summary>Premier jour de la periode d'acquisition qui contient la date.</summary>
    public static DateOnly DebutPeriode(DateOnly date) =>
        date.Month >= 6
            ? new DateOnly(date.Year, 6, 1)
            : new DateOnly(date.Year - 1, 6, 1);

    /// <summary>Dernier jour de la periode d'acquisition qui contient la date.</summary>
    public static DateOnly FinPeriode(DateOnly date) => DebutPeriode(date).AddYears(1).AddDays(-1);

    /// <summary>
    /// Jours acquis a la date indiquee : 2,5 par mois entier ecoule depuis le
    /// debut de la periode, plafonnes a 25. Le mois en cours ne compte pas.
    /// </summary>
    public static double Acquis(DateOnly date)
    {
        var debut = DebutPeriode(date);

        var mois = (date.Year - debut.Year) * 12 + (date.Month - debut.Month);

        return Math.Min(Plafond, Math.Max(0, mois) * JoursParMois);
    }
}
