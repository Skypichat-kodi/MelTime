namespace MelTime.Core.Agenda;

/// <summary>
/// Repartition des majorations d'une periode, en heures decimales.
///
/// Les trois tranches s'additionnent pour donner <see cref="Equivalent"/> :
/// les heures supplementaires jusqu'a 39 h comptent 1,10, celles au-dela 1,25,
/// et les heures du dimanche 1,50.
/// </summary>
public readonly record struct DetailMajorations(double Dix, double VingtCinq, double Dimanche)
{
    /// <summary>Periode sans aucune heure majoree.</summary>
    public static DetailMajorations Aucune => default;

    /// <summary>
    /// Heures gagnees par les majorations, en heures normales : une heure
    /// supplementaire a 10 % ajoute 0,10 h, une heure du dimanche 0,50 h.
    /// A ajouter au temps travaille pour obtenir l'equivalent paye.
    /// </summary>
    public double Supplement =>
        Dix * (Majorations.TauxSupplementaireFaible - 1)
        + VingtCinq * (Majorations.TauxSupplementaireFort - 1)
        + Dimanche * (Majorations.TauxDimanche - 1);

    /// <summary>Vrai si aucune heure de la periode n'est majoree.</summary>
    public bool EstVide => Dix <= 0 && VingtCinq <= 0 && Dimanche <= 0;

    /// <summary>Somme deux periodes, pour cumuler un mois ou une annee.</summary>
    public DetailMajorations Plus(DetailMajorations autre) =>
        new(Dix + autre.Dix, VingtCinq + autre.VingtCinq, Dimanche + autre.Dimanche);

    /// <summary>Heures supplementaires a 10 %.</summary>
    public TimeSpan DureeDix => TimeSpan.FromHours(Dix);

    /// <summary>Heures supplementaires a 25 %.</summary>
    public TimeSpan DureeVingtCinq => TimeSpan.FromHours(VingtCinq);

    /// <summary>Heures du dimanche majorees a 50 %.</summary>
    public TimeSpan DureeDimanche => TimeSpan.FromHours(Dimanche);
}

/// <summary>
/// Majorations appliquees aux heures d'une semaine.
///
/// Trois regles se combinent :
///   - les heures accomplies au-dela du seuil legal de 35 h sont des heures
///     supplementaires, majorees de 10 % jusqu'a 39 h, puis de 25 % ;
///   - les heures du dimanche sont majorees de 50 % ;
///   - une heure ne recoit qu'une majoration : celle du dimanche l'emporte,
///     elle n'est pas cumulee avec celle des heures supplementaires.
///
/// Le contrat hebdomadaire du client n'entre pas dans ce calcul : il sert a
/// mesurer le manque, pas a fixer le seuil des majorations. Un contrat de
/// 36 h 45 produit donc 1 h 45 d'heures supplementaires des la premiere
/// heure au-dela de 35 h.
/// </summary>
public static class Majorations
{
    /// <summary>Majoration des heures supplementaires jusqu'a 39 h.</summary>
    public const double TauxSupplementaireFaible = 1.10;

    /// <summary>Majoration des heures supplementaires au-dela de 39 h.</summary>
    public const double TauxSupplementaireFort = 1.25;

    /// <summary>Majoration des heures accomplies le dimanche.</summary>
    public const double TauxDimanche = 1.50;

    /// <summary>Seuil legal : au-dela, les heures sont supplementaires.</summary>
    public const double SeuilLegal = 35.0;

    /// <summary>Seuil au-dela duquel la majoration passe de 10 % a 25 %.</summary>
    public const double SeuilSupplementaire = 39.0;

    /// <summary>Index du dimanche dans une semaine, du lundi au dimanche.</summary>
    private const int IndexDimanche = 6;

    /// <summary>
    /// Repartit les heures de la semaine entre les trois tranches majorees.
    ///
    /// Une journee non prise en charge est ignoree : ses heures ne sont pas
    /// payees, elles ne peuvent donc pas etre majorees.
    /// </summary>
    public static DetailMajorations Calculer(SemaineTravail semaine) =>
        Calculer(semaine, null, null);

    /// <summary>
    /// Variante restreinte a un intervalle de dates, pour un mois civil.
    ///
    /// Le cumul hebdomadaire reste calcule sur la semaine entiere : c'est lui
    /// qui decide du passage de 10 % a 25 %. Seules les heures des journees
    /// retenues entrent dans le total. Sans cela, une semaine a cheval sur
    /// deux mois disparaitrait de l'un des deux, dimanche compris.
    /// </summary>
    public static DetailMajorations Calculer(SemaineTravail semaine, DateOnly? depuis, DateOnly? jusqua)
    {
        ArgumentNullException.ThrowIfNull(semaine);

        var cumul = 0.0;
        var dix = 0.0;
        var vingtCinq = 0.0;
        var dimanche = 0.0;

        for (var index = 0; index < semaine.Jours.Count; index++)
        {
            var jour = semaine.Jours[index];

            if (jour.MaladieNonPayee)
            {
                continue;
            }

            // Une journee de solidarite est travaillee mais non payee : elle ne
            // peut donc ni produire d'heures supplementaires, ni en faire
            // basculer d'autres dans la tranche a 25 %.
            if (jour.Solidarite)
            {
                continue;
            }

            // Un jour ferie chome est paye mais pas travaille : il ne doit pas
            // davantage peser sur le seuil des 35 h.
            if (jour.FeriePaye)
            {
                continue;
            }

            // Un conge paye, pas davantage : il est paye, mais n'est pas du
            // temps de travail effectif.
            if (jour.Conge)
            {
                continue;
            }

            // Un arret maladie non plus, qu'il soit pris en charge ou non.
            if (jour.Maladie)
            {
                continue;
            }

            var heures = (jour.DureeTravaillee ?? TimeSpan.Zero).TotalHours;

            if (heures <= 0)
            {
                continue;
            }

            // La journee compte-t-elle dans la periode demandee ?
            var retenue = (depuis is null || jour.Date >= depuis)
                && (jusqua is null || jour.Date <= jusqua);

            // Le dimanche l'emporte : ses heures ne recoivent pas en plus la
            // majoration des heures supplementaires.
            if (index == IndexDimanche)
            {
                if (retenue)
                {
                    dimanche += heures;
                }

                cumul += heures;
                continue;
            }

            // Part des heures encore couvertes par le seuil legal de 35 h.
            var normales = Math.Min(heures, Math.Max(0, SeuilLegal - cumul));
            var reste = heures - normales;

            // Au-dela de 35 h, la majoration augmente apres 39 h.
            var plafondFaible = Math.Max(0, SeuilSupplementaire - Math.Max(cumul, SeuilLegal));
            var faibles = Math.Min(reste, plafondFaible);

            if (retenue)
            {
                dix += faibles;
                vingtCinq += reste - faibles;
            }

            cumul += heures;
        }

        return new DetailMajorations(dix, vingtCinq, dimanche);
    }

    /// <summary>
    /// Equivalent paye d'une semaine : les heures payees, augmentees des
    /// majorations. Les heures de solidarite en sont exclues.
    /// Multiplie par le taux horaire, il donne le salaire.
    /// </summary>
    public static double HeuresMajorees(SemaineTravail semaine)
    {
        ArgumentNullException.ThrowIfNull(semaine);

        return semaine.TotalPaye.TotalHours + Calculer(semaine).Supplement;
    }
}
