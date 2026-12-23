using System.Globalization;

namespace MelTime.Core.Agenda;

/// <summary>
/// Une feuille de temps hebdomadaire : sept journees, du lundi au dimanche,
/// et les totaux qui en decoulent.
/// La numerotation suit la norme ISO 8601 (semaine du lundi, 1 a 53).
/// </summary>
public sealed class SemaineTravail
{
    private readonly JourneeTravail[] _jours;

    private SemaineTravail(int anneeIso, int numero, DateOnly lundi, JourneeTravail[] jours)
    {
        AnneeIso = anneeIso;
        Numero = numero;
        Lundi = lundi;
        _jours = jours;
    }

    /// <summary>Annee ISO de la semaine (peut differer de l'annee civile en debut et fin d'annee).</summary>
    public int AnneeIso { get; }

    /// <summary>Numero de semaine ISO, de 1 a 53.</summary>
    public int Numero { get; }

    /// <summary>Date du lundi de la semaine.</summary>
    public DateOnly Lundi { get; }

    /// <summary>
    /// Contrat effectif de cette semaine, en minutes.
    /// Initialise a partir de la fiche client, puis conserve tel quel :
    /// modifier le contrat d'un client ne reecrit pas l'historique.
    /// </summary>
    public int ContratHebdomadaireMinutes { get; set; } = 2100;

    /// <summary>Les sept journees, du lundi (index 0) au dimanche (index 6).</summary>
    public IReadOnlyList<JourneeTravail> Jours => _jours;

    /// <summary>Cree une semaine vide a partir d'une annee et d'un numero ISO.</summary>
    public static SemaineTravail Creer(int anneeIso, int numero)
    {
        var total = SemainesDansLAnnee(anneeIso);

        if (numero < 1 || numero > total)
        {
            throw new ArgumentOutOfRangeException(
                nameof(numero),
                $"L'annee {anneeIso} ne compte pas de semaine {numero} (1 a {total}).");
        }

        var lundi = LundiDeLaSemaine(anneeIso, numero);
        var jours = new JourneeTravail[7];

        for (var index = 0; index < jours.Length; index++)
        {
            jours[index] = new JourneeTravail { Date = lundi.AddDays(index) };
        }

        return new SemaineTravail(anneeIso, numero, lundi, jours);
    }

    /// <summary>Cree une semaine vide contenant la date indiquee.</summary>
    public static SemaineTravail CreerAutourDe(DateOnly date)
    {
        var (anneeIso, numero) = SemaineIsoDe(date);
        return Creer(anneeIso, numero);
    }

    /// <summary>
    /// Detail des majorations : heures supplementaires a 10 %, a 25 %, et
    /// heures du dimanche majorees a 50 %.
    /// </summary>
    public DetailMajorations Detail => Majorations.Calculer(this);

    /// <summary>
    /// Equivalent en heures non majorees, majorations comprises : heures
    /// supplementaires a 10 % puis 25 %, et dimanche a 50 %.
    /// </summary>
    public double HeuresMajorees => Majorations.HeuresMajorees(this);

    /// <summary>Total des heures travaillees de la semaine.</summary>
    public TimeSpan TotalTravaille
    {
        get
        {
            var total = TimeSpan.Zero;

            foreach (var jour in _jours)
            {
                // Un arret, un jour ferie chome ou un conge ne sont pas du temps
                // de travail effectif : leurs horaires restent affiches, mais
                // n'entrent pas dans le total.
                if (jour.Maladie || jour.MaladieNonPayee || jour.FeriePaye || jour.Conge)
                {
                    continue;
                }

                total += jour.DureeTravaillee ?? TimeSpan.Zero;
            }

            return total;
        }
    }

    /// <summary>
    /// Heures de ferie chome de la semaine : payees, mais pas travaillees.
    /// Elles couvrent le contrat sans entrer dans le total ni dans les
    /// majorations.
    /// </summary>
    public TimeSpan TotalFeriePaye
    {
        get
        {
            var total = TimeSpan.Zero;

            foreach (var jour in _jours)
            {
                if (jour.FeriePaye && !jour.MaladieNonPayee)
                {
                    total += jour.DureeTravaillee ?? jour.DureeFerie;
                }
            }

            return total;
        }
    }

    /// <summary>
    /// Heures de solidarite de la semaine : travaillees, mais non payees.
    /// Elles sont donc retirees du calcul des salaires.
    /// </summary>
    public TimeSpan TotalSolidarite
    {
        get
        {
            var total = TimeSpan.Zero;

            foreach (var jour in _jours)
            {
                if (jour.Solidarite && !jour.MaladieNonPayee)
                {
                    total += jour.DureeTravaillee ?? TimeSpan.Zero;
                }
            }

            return total;
        }
    }

    /// <summary>
    /// Heures de conge paye de la semaine : payees, mais pas travaillees.
    /// Elles couvrent le contrat sans entrer dans le total ni dans les
    /// majorations.
    /// </summary>
    public TimeSpan TotalCongePaye
    {
        get
        {
            var total = TimeSpan.Zero;

            foreach (var jour in _jours)
            {
                if (jour.Conge && !jour.MaladieNonPayee)
                {
                    total += jour.DureeTravaillee ?? jour.DureeConge;
                }
            }

            return total;
        }
    }

    /// <summary>
    /// Heures d'arret maladie pris en charge : payees, mais pas travaillees.
    /// Elles couvrent le contrat sans entrer dans le total ni dans les
    /// majorations. Les jours de carence restent hors de ce total.
    /// </summary>
    public TimeSpan TotalMaladiePayee
    {
        get
        {
            var total = TimeSpan.Zero;

            foreach (var jour in _jours)
            {
                if (jour.Maladie && !jour.MaladieNonPayee)
                {
                    total += jour.DureeTravaillee ?? jour.DureeMaladie;
                }
            }

            return total;
        }
    }

    /// <summary>
    /// Heures qui produisent le salaire : le travail effectif, moins la part
    /// de solidarite qui n'est pas payee, plus les jours feries chomes, les
    /// conges payes et les arrets pris en charge.
    /// </summary>
    public TimeSpan TotalPaye =>
        TotalTravaille - TotalSolidarite + TotalFeriePaye + TotalCongePaye + TotalMaladiePayee;

    /// <summary>
    /// Heures qui couvrent le contrat : le travail effectif, les jours feries
    /// chomes, les conges payes et les arrets pris en charge. C'est sur cette
    /// quantite que se mesure le manque.
    /// </summary>
    public TimeSpan TotalCouvert =>
        TotalTravaille + TotalFeriePaye + TotalCongePaye + TotalMaladiePayee;

    /// <summary>
    /// Heures effectuees au-dela du contrat hebdomadaire.
    /// Zero si le contrat n'est pas atteint.
    /// </summary>
    public TimeSpan HeuresSupplementaires(TimeSpan contratHebdomadaire)
    {
        var excedent = TotalTravaille - contratHebdomadaire;
        return excedent > TimeSpan.Zero ? excedent : TimeSpan.Zero;
    }

    /// <summary>Heures supplementaires calculees avec le contrat propre a cette semaine.</summary>
    public TimeSpan HeuresSupplementaires() =>
        HeuresSupplementaires(TimeSpan.FromMinutes(ContratHebdomadaireMinutes));

    /// <summary>
    /// Verifie la coherence de toutes les journees.
    /// Retourne un message par anomalie, prefixe de la date concernee.
    /// </summary>
    public IReadOnlyList<string> Valider()
    {
        var erreurs = new List<string>();

        foreach (var jour in _jours)
        {
            foreach (var anomalie in jour.Valider())
            {
                erreurs.Add($"{jour.Date:dd/MM/yyyy} : {anomalie}");
            }
        }

        return erreurs;
    }

    // ------------------------------------------------------------------
    // Conversions ISO 8601
    // ------------------------------------------------------------------

    /// <summary>Date du lundi d'une semaine ISO donnee.</summary>
    public static DateOnly LundiDeLaSemaine(int anneeIso, int numero) =>
        DateOnly.FromDateTime(ISOWeek.ToDateTime(anneeIso, numero, DayOfWeek.Monday));

    /// <summary>Annee ISO et numero de semaine d'une date donnee.</summary>
    public static (int AnneeIso, int Numero) SemaineIsoDe(DateOnly date)
    {
        var valeur = date.ToDateTime(TimeOnly.MinValue);
        return (ISOWeek.GetYear(valeur), ISOWeek.GetWeekOfYear(valeur));
    }

    /// <summary>Nombre de semaines ISO d'une annee : 52, ou 53 les annees longues.</summary>
    public static int SemainesDansLAnnee(int anneeIso) => ISOWeek.GetWeeksInYear(anneeIso);
}
