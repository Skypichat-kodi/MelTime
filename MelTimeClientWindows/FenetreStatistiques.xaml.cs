using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MelTime.Core.Agenda;
using MelTime.Core.Api;
using MelTime.Core.Modeles;

namespace MelTime.ClientWindows;

/// <summary>
/// Fenetre « Statistiques » : la semaine affichee, le mois civil en cours et
/// les 52 dernieres semaines, avec absences et salaires.
///
/// La semaine est passee a la construction : elle reflete ce qui est a
/// l'ecran, y compris une saisie non encore enregistree. Le mois et l'annee
/// sont relus a l'ouverture, comme sur Android.
/// </summary>
public partial class FenetreStatistiques : Window
{
    private readonly ClientApi _api;
    private readonly SemaineApi _semaine;

    private TimeSpan _heuresMois;
    private TimeSpan _heuresAnnee;
    private double _majoreesMois;
    private double _majoreesAnnee;
    private TimeSpan _solidariteMois;
    private TimeSpan _ferieMois;
    private TimeSpan _congeMois;
    private TimeSpan _maladieMois;
    private TimeSpan _solidariteAnnee;
    private TimeSpan _ferieAnnee;
    private TimeSpan _congeAnnee;
    private TimeSpan _maladieAnnee;

    private decimal? _tauxBrut;
    private decimal? _tauxNet;

    public FenetreStatistiques(ClientApi api, SemaineApi semaine)
    {
        InitializeComponent();

        _api = api;
        _semaine = semaine;

        SourceInitialized += (_, _) =>
        {
            ThemeSombre.Appliquer(this);
            ThemeSombre.ArrondirCoins(this);
        };

        Loaded += async (_, _) =>
        {
            AfficherSemaine();
            await ChargerReglagesAsync();
            await ChargerMoisAsync();
            await ChargerSoldeAsync();
        };
    }

    // ------------------------------------------------------------------
    // Semaine affichee : les valeurs viennent du modele en cours
    // ------------------------------------------------------------------

    private void AfficherSemaine()
    {
        var contrat = TimeSpan.FromMinutes(_semaine.ContratHebdomadaireMinutes);

        var travaille = EnDuree(_semaine.TotalTravaille);
        var couvert = travaille + EnDuree(_semaine.Ferie) + EnDuree(_semaine.CongePaye)
            + EnDuree(_semaine.MaladiePayee);

        var manque = couvert < contrat ? contrat - couvert : TimeSpan.Zero;
        var supDix = EnDuree(_semaine.SupDix);
        var supVingtCinq = EnDuree(_semaine.SupVingtCinq);
        var dimanche = EnDuree(_semaine.Dimanche);

        TexteSupSemaine.Text = _semaine.SupDix;
        TexteSupVingtCinqSemaine.Text = _semaine.SupVingtCinq;
        TexteDimancheSemaine.Text = _semaine.Dimanche;
        TexteManqueSemaine.Text = Durees.Formater(manque);

        AfficherDifference(TexteDiffSemaine, supDix + supVingtCinq + dimanche, manque);

        AfficherTravaille(
            TexteTravailleSemaine,
            travaille,
            EnDuree(_semaine.Solidarite),
            EnDuree(_semaine.Ferie),
            EnDuree(_semaine.CongePaye),
            EnDuree(_semaine.MaladiePayee));

        AfficherMontantSemaine(_semaine.HeuresMajorees);
    }

    // ------------------------------------------------------------------
    // Mois civil en cours
    // ------------------------------------------------------------------

    private async Task ChargerMoisAsync()
    {
        var aujourdhui = DateTime.Today;

        try
        {
            var total = await _api.TotalMoisAsync(aujourdhui.Year, aujourdhui.Month);

            TexteSupMois.Text = total.SupDix;
            TexteSupVingtCinqMois.Text = total.SupVingtCinq;
            TexteDimancheMois.Text = total.Dimanche;
            TexteManqueMois.Text = total.Manquantes;

            AfficherDifference(
                TexteDiffMois,
                EnDuree(total.SupDix) + EnDuree(total.SupVingtCinq) + EnDuree(total.Dimanche),
                EnDuree(total.Manquantes));

            _heuresMois = EnDuree(total.TotalTravaille);
            _majoreesMois = EnNombre(total.HeuresMajorees);
            _solidariteMois = EnDuree(total.Solidarite);
            _ferieMois = EnDuree(total.Ferie);
            _congeMois = EnDuree(total.CongePaye);
            _maladieMois = EnDuree(total.MaladiePayee);

            AfficherSalairesPeriodes();
        }
        catch (Exception)
        {
            TexteSupMois.Text = "—";
            TexteSupVingtCinqMois.Text = "—";
            TexteDimancheMois.Text = "—";
            TexteManqueMois.Text = "—";
        }
    }

    // ------------------------------------------------------------------
    // 52 dernieres semaines
    // ------------------------------------------------------------------

    private async Task ChargerSoldeAsync()
    {
        try
        {
            var solde = await _api.SoldeAsync();

            TexteSupAn.Text = solde.SupDix;
            TexteSupVingtCinqAn.Text = solde.SupVingtCinq;
            TexteDimancheAn.Text = solde.Dimanche;
            TexteManqueAn.Text = solde.Manquantes;

            var acquis = solde.CongesAcquis.ToString("0.#", CultureInfo.GetCultureInfo("fr-FR"));
            TexteConges.Text = $"Congés {solde.CongesPris}/{acquis}";
            TexteMaladie.Text = $"Maladie {solde.JoursMaladie} j";

            AfficherDifference(
                TexteDiffAn,
                EnDuree(solde.SupDix) + EnDuree(solde.SupVingtCinq) + EnDuree(solde.Dimanche),
                EnDuree(solde.Manquantes));

            _heuresAnnee = EnDuree(solde.TotalTravaille);
            _majoreesAnnee = EnNombre(solde.HeuresMajorees);
            _solidariteAnnee = EnDuree(solde.Solidarite);
            _ferieAnnee = EnDuree(solde.Ferie);
            _congeAnnee = EnDuree(solde.CongePaye);
            _maladieAnnee = EnDuree(solde.MaladiePayee);

            AfficherSalairesPeriodes();
        }
        catch (Exception)
        {
            TexteSupAn.Text = "—";
            TexteSupVingtCinqAn.Text = "—";
            TexteDimancheAn.Text = "—";
            TexteManqueAn.Text = "—";
            TexteConges.Text = "—";
            TexteMaladie.Text = "—";
        }
    }

    // ------------------------------------------------------------------
    // Salaires
    // ------------------------------------------------------------------

    private async Task ChargerReglagesAsync()
    {
        try
        {
            var reglages = await _api.ReglagesAsync();

            var heuresMensuelles = Mensualisation.Heures;

            _tauxBrut = reglages.SalaireBrut is > 0
                ? (decimal?)((double)reglages.SalaireBrut.Value / heuresMensuelles)
                : null;

            _tauxNet = reglages.SalaireNet is > 0
                ? (decimal?)((double)reglages.SalaireNet.Value / heuresMensuelles)
                : null;

            RunSalaireBrut.Text = reglages.SalaireBrut is > 0
                ? $"{reglages.SalaireBrut.Value:N2} € brut  ·  "
                : "— brut  ·  ";

            RunSalaireNet.Text = reglages.SalaireNet is > 0
                ? $"{reglages.SalaireNet.Value:N2} € net"
                : "— net";

            AfficherSalairesPeriodes();
        }
        catch (Exception)
        {
            // Sans salaires enregistres, les colonnes restent vides.
        }
    }

    private void AfficherMontantSemaine(double majorees)
    {
        TexteBrutSemaine.Text = Montant(_tauxBrut, majorees);
        TexteNetSemaine.Text = Montant(_tauxNet, majorees);
    }

    private void AfficherSalairesPeriodes()
    {
        AfficherMontantSemaine(_semaine.HeuresMajorees);

        AfficherTravaille(
            TexteTravailleMois,
            _heuresMois,
            _solidariteMois,
            _ferieMois,
            _congeMois,
            _maladieMois);

        TexteBrutMois.Text = Montant(_tauxBrut, _majoreesMois);
        TexteNetMois.Text = Montant(_tauxNet, _majoreesMois);

        AfficherTravaille(
            TexteTravailleAn,
            _heuresAnnee,
            _solidariteAnnee,
            _ferieAnnee,
            _congeAnnee,
            _maladieAnnee);

        TexteBrutAn.Text = Montant(_tauxBrut, _majoreesAnnee);
        TexteNetAn.Text = Montant(_tauxNet, _majoreesAnnee);
    }

    // ------------------------------------------------------------------
    // Affichage
    // ------------------------------------------------------------------

    private static void AfficherTravaille(
        System.Windows.Controls.TextBlock cible,
        TimeSpan travaille,
        TimeSpan solidarite,
        TimeSpan ferie,
        TimeSpan conge,
        TimeSpan maladie)
    {
        cible.Inlines.Clear();
        cible.Inlines.Add(new System.Windows.Documents.Run(Durees.Formater(travaille)));

        if (ferie > TimeSpan.Zero)
        {
            cible.Inlines.Add(new System.Windows.Documents.Run($" + ({Durees.Formater(ferie)}) férié")
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x5B, 0xC8))
            });
        }

        if (conge > TimeSpan.Zero)
        {
            cible.Inlines.Add(new System.Windows.Documents.Run($" + ({Durees.Formater(conge)}) congé")
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4))
            });
        }

        if (maladie > TimeSpan.Zero)
        {
            cible.Inlines.Add(new System.Windows.Documents.Run($" + ({Durees.Formater(maladie)}) maladie")
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x5B, 0x5B))
            });
        }

        if (solidarite > TimeSpan.Zero)
        {
            cible.Inlines.Add(new System.Windows.Documents.Run($" − ({Durees.Formater(solidarite)}) solidarité")
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x00))
            });
        }
    }

    private void AfficherDifference(
        System.Windows.Controls.TextBlock cible,
        TimeSpan supplementaires,
        TimeSpan manquantes)
    {
        var difference = supplementaires - manquantes;

        cible.Text = difference > TimeSpan.Zero
            ? "+" + Durees.Formater(difference)
            : Durees.Formater(difference);

        cible.Foreground = difference > TimeSpan.Zero
            ? (Brush)FindResource("Accent")
            : difference < TimeSpan.Zero
                ? (Brush)FindResource("Erreur")
                : (Brush)FindResource("Texte");
    }

    private static string Montant(decimal? taux, double heures) =>
        taux is null || heures <= 0
            ? "—"
            : $"{(decimal)heures * taux.Value:N2} €";

    private static double EnNombre(string? texte) =>
        double.TryParse(texte, NumberStyles.Any, CultureInfo.InvariantCulture, out var valeur)
            ? valeur
            : 0;

    private static TimeSpan EnDuree(string? texte)
    {
        if (string.IsNullOrWhiteSpace(texte))
        {
            return TimeSpan.Zero;
        }

        var negatif = texte.StartsWith("-", StringComparison.Ordinal);
        var parties = (negatif ? texte[1..] : texte).Split(':');

        if (parties.Length != 2
            || !int.TryParse(parties[0], out var heures)
            || !int.TryParse(parties[1], out var minutes))
        {
            return TimeSpan.Zero;
        }

        var duree = new TimeSpan(heures, minutes, 0);
        return negatif ? duree.Negate() : duree;
    }

    // ------------------------------------------------------------------
    // Fenetre
    // ------------------------------------------------------------------

    private void BoutonFermer_Click(object sender, RoutedEventArgs e) => Close();

    private void Fenetre_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    private void ZoneDeplacement_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
