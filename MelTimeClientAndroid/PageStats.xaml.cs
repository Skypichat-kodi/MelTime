using System.Globalization;
using MelTime.Core.Agenda;
using MelTime.Core.Api;

namespace MelTimeClientAndroid;

/// <summary>
/// Statistiques d'heures : pour la semaine affichee, le mois et l'annee,
/// les heures faites au-dela de 35 h, celles qui manquent au regard du
/// contrat, et la difference qui en resulte.
///
/// Les absences sont presentees a part : elles ne se melangent pas aux heures.
/// </summary>
public partial class PageStats : ContentPage
{
    private static readonly Color CouleurSupplementaires = Color.FromArgb("#0078D4");
    private static readonly Color CouleurManquantes = Color.FromArgb("#FF5B5B");
    private static readonly Color CouleurTexte = Color.FromArgb("#F2F2F2");
    private static readonly Color CouleurSecondaire = Color.FromArgb("#A0A0A0");
    private static readonly Color CouleurEntete = Color.FromArgb("#2E2E2E");
    private static readonly Color CouleurAbsences = Color.FromArgb("#242424");
    private static readonly Color CouleurSolidarite = Color.FromArgb("#FFA500");

    /// <summary>Heures de ferie chome : payees, mais non travaillees.</summary>
    private static readonly Color CouleurFerie = Color.FromArgb("#8E5BC8");

    /// <summary>Heures de conge paye : payees, mais non travaillees.</summary>
    private static readonly Color CouleurConge = Color.FromArgb("#0078D4");

    /// <summary>Heures d arret maladie pris en charge : payees, non travaillees.</summary>
    private static readonly Color CouleurMaladie = Color.FromArgb("#FF5B5B");

    private static readonly TimeSpan SeuilLegal = TimeSpan.FromHours(35);

    private readonly ClientApi _api;
    private readonly SemaineApi _semaine;

    public PageStats(ClientApi api, SemaineApi semaine)
    {
        InitializeComponent();

        _api = api;
        _semaine = semaine;

        ConstruireTableau();

        Loaded += async (_, _) => await ChargerAsync();
    }

    /// <summary>Le tableau se lit mieux en paysage.</summary>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        OrientationEcran.Paysage();
    }

    private void ConstruireTableau()
    {
        // Le tableau defile horizontalement : toutes les colonnes ont donc une
        // largeur fixe, sans quoi le defilement n'aurait rien a faire defiler.

        // Periode : un simple mot, donc une colonne etroite.
        Tableau.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(80)));

        // Les cinq colonnes de durees courtes.
        for (var colonne = 1; colonne <= 5; colonne++)
        {
            Tableau.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(70)));
        }

        // Travaille : large, car elle peut porter plusieurs valeurs
        // (« 32:00 + (07:00) conge − (04:45) solidarite »).
        Tableau.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(360)));

        // Brut et net : montants.
        Tableau.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(90)));
        Tableau.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(90)));

        // Quatre lignes seulement : les trois periodes et leurs en-tetes.
        // Les absences et le salaire moyen ajoutent les leurs au moment voulu.
        for (var ligne = 0; ligne < 4; ligne++)
        {
            Tableau.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }

        AjouterEntete(0, 0, "PÉR.");
        AjouterEntete(0, 1, "10 %");
        AjouterEntete(0, 2, "25 %");
        AjouterEntete(0, 3, "DIM.");
        AjouterEntete(0, 4, "MANQ.");
        AjouterEntete(0, 5, "DIFF.");
        AjouterEntete(0, 6, "TRAVAILLÉ");
        AjouterEntete(0, 7, "BRUT");
        AjouterEntete(0, 8, "NET");

        AjouterLibelle(1, "Semaine");
        AjouterLibelle(2, "Mois");
        AjouterLibelle(3, "Année");

        _lignes[0] = (1, ValueLigne(1));
        _lignes[1] = (2, ValueLigne(2));
        _lignes[2] = (3, ValueLigne(3));
    }

    private readonly (int Ligne, Label[] Valeurs)[] _lignes = new (int, Label[])[3];

    private Label[] ValueLigne(int ligne)
    {
        var valeurs = new Label[8];

        for (var colonne = 1; colonne <= 8; colonne++)
        {
            valeurs[colonne - 1] = new Label
            {
                Text = "—",
                FontSize = 11,
                FontAttributes = colonne == 5 ? FontAttributes.Bold : FontAttributes.None,
                LineBreakMode = LineBreakMode.NoWrap,
                // La colonne TRAVAILLE se lit a gauche, comme sur Windows :
                // ses valeurs portent des suffixes de longueur variable.
                HorizontalTextAlignment = colonne == 6 ? TextAlignment.Start : TextAlignment.Center,
                TextColor = colonne switch
                {
                    1 or 2 or 3 => CouleurSupplementaires,
                    4 => CouleurManquantes,
                    _ => CouleurTexte
                },
                VerticalOptions = LayoutOptions.Center,
                Margin = new Thickness(4, 4)
            };

            Tableau.Children.Add(valeurs[colonne - 1]);
            Grid.SetRow(valeurs[colonne - 1], ligne);
            Grid.SetColumn(valeurs[colonne - 1], colonne);
        }

        return valeurs;
    }

    private void AjouterEntete(int ligne, int colonne, string texte)
    {
        var cellule = new Border
        {
            BackgroundColor = CouleurEntete,
            Padding = new Thickness(10, 5),
            Content = new Label
            {
                Text = texte,
                FontSize = 9,
                FontAttributes = FontAttributes.Bold,
                TextColor = CouleurSecondaire,
                LineBreakMode = LineBreakMode.NoWrap,
                HorizontalTextAlignment = colonne == 6 ? TextAlignment.Start : TextAlignment.Center
            }
        };

        Tableau.Children.Add(cellule);
        Grid.SetRow(cellule, ligne);
        Grid.SetColumn(cellule, colonne);
    }

    private void AjouterLibelle(int ligne, string texte)
    {
        var cellule = new Border
        {
            Padding = new Thickness(6, 4),
            Content = new Label
            {
                Text = texte,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                TextColor = CouleurTexte,
                LineBreakMode = LineBreakMode.NoWrap,
                VerticalOptions = LayoutOptions.Center
            }
        };

        Tableau.Children.Add(cellule);
        Grid.SetRow(cellule, ligne);
        Grid.SetColumn(cellule, 0);
    }

    // ------------------------------------------------------------------
    // Chargement
    // ------------------------------------------------------------------

    /// <summary>Taux horaire brut et net, deduits des salaires mensuels.</summary>
    private decimal? _tauxBrut;
    private decimal? _tauxNet;

    /// <summary>Salaires mensuels saisis, pour l'encadre de pied de tableau.</summary>
    private decimal? _salaireBrut;
    private decimal? _salaireNet;

    private async Task ChargerAsync()
    {
        await ChargerTauxAsync();

        ChargerSemaineAffichee();

        await ChargerMoisAsync();
        await ChargerAnneeAsync();
    }

    /// <summary>
    /// Le taux horaire se deduit du salaire mensuel et des heures
    /// mensualisees legales, soit 151,67 h (35 x 52 / 12). Le contrat est
    /// informatif : il n entre pas dans ce calcul.
    /// </summary>
    private async Task ChargerTauxAsync()
    {
        try
        {
            var reglages = await _api.ReglagesAsync();

            // Reference legale de 151,67 h, independante du contrat du client.
            var heuresMensuelles = Mensualisation.Heures;

            if (heuresMensuelles <= 0)
            {
                return;
            }

            _tauxBrut = reglages.SalaireBrut is > 0
                ? (decimal?)((double)reglages.SalaireBrut.Value / heuresMensuelles)
                : null;

            _salaireBrut = reglages.SalaireBrut;
            _salaireNet = reglages.SalaireNet;

            _tauxNet = reglages.SalaireNet is > 0
                ? (decimal?)((double)reglages.SalaireNet.Value / heuresMensuelles)
                : null;
        }
        catch (Exception)
        {
            // Sans salaires enregistres, les colonnes restent vides.
        }
    }

    /// <summary>
    /// Remplit la ligne « Semaine » avec la semaine civile en cours, et non
    /// celle qui est consultee : c'est la reference du quotidien.
    /// </summary>
    /// <summary>
    /// Remplit la ligne « Semaine » avec la semaine consultee, celle que
    /// l'utilisateur a sous les yeux.
    /// </summary>
    private void ChargerSemaineAffichee()
    {
        var total = EnDuree(_semaine.TotalTravaille);
        var contrat = TimeSpan.FromMinutes(_semaine.ContratHebdomadaireMinutes);

        var manquantes = total < contrat ? contrat - total : TimeSpan.Zero;

        Remplir(0, EnDuree(_semaine.SupDix), EnDuree(_semaine.SupVingtCinq), EnDuree(_semaine.Dimanche), manquantes, total, EnDuree(_semaine.Solidarite), EnDuree(_semaine.Ferie), EnDuree(_semaine.CongePaye), EnDuree(_semaine.MaladiePayee), _semaine.HeuresMajorees);
    }

    private async Task ChargerMoisAsync()
    {
        try
        {
            // Le mois civil en cours, et non celui de la semaine consultee.
            var aujourdhui = DateTime.Today;

            var mois = await _api.TotalMoisAsync(aujourdhui.Year, aujourdhui.Month);

            Remplir(1, EnDuree(mois.SupDix), EnDuree(mois.SupVingtCinq), EnDuree(mois.Dimanche), EnDuree(mois.Manquantes), EnDuree(mois.TotalTravaille), EnDuree(mois.Solidarite), EnDuree(mois.Ferie), EnDuree(mois.CongePaye), EnDuree(mois.MaladiePayee), EnNombre(mois.HeuresMajorees));
        }
        catch (Exception)
        {
            // Le mois est une information annexe : son echec ne doit pas
            // empecher le reste du tableau de s'afficher.
        }
    }

    private async Task ChargerAnneeAsync()
    {
        try
        {
            var solde = await _api.SoldeAsync();

            Remplir(2, EnDuree(solde.SupDix), EnDuree(solde.SupVingtCinq), EnDuree(solde.Dimanche), EnDuree(solde.Manquantes), EnDuree(solde.TotalTravaille), EnDuree(solde.Solidarite), EnDuree(solde.Ferie), EnDuree(solde.CongePaye), EnDuree(solde.MaladiePayee), EnNombre(solde.HeuresMajorees));

            AjouterAbsences(solde.CongesPris, solde.CongesAcquis, solde.JoursMaladie);
            AjouterSalaireMoyen(EnDuree(solde.TotalTravaille));
        }
        catch (Exception)
        {
            // Idem : le bilan annuel reste indicatif.
        }
    }

    private void Remplir(int index, TimeSpan supDix, TimeSpan supVingtCinq, TimeSpan dimanche, TimeSpan manquantes, TimeSpan travaille, TimeSpan solidarite, TimeSpan ferie, TimeSpan conge, TimeSpan maladie, double majorees)
    {
        var (_, valeurs) = _lignes[index];

        // La difference reste mesuree sur la somme des trois tranches.
        var supplementaires = supDix + supVingtCinq + dimanche;
        var difference = supplementaires - manquantes;

        valeurs[0].Text = Durees.Formater(supDix);
        valeurs[1].Text = Durees.Formater(supVingtCinq);
        valeurs[2].Text = Durees.Formater(dimanche);
        valeurs[3].Text = Durees.Formater(manquantes);

        valeurs[4].Text = difference > TimeSpan.Zero
            ? "+" + Durees.Formater(difference)
            : Durees.Formater(difference);

        valeurs[4].TextColor = difference > TimeSpan.Zero
            ? CouleurSupplementaires
            : difference < TimeSpan.Zero ? CouleurManquantes : CouleurTexte;

        // Les salaires se calculent sur l'equivalent en heures majorees :
        // heures supplementaires a 10 % puis 25 %, dimanche a 50 %.
        AfficherTravaille(valeurs[5], travaille, solidarite, ferie, conge, maladie);
        valeurs[6].Text = Montant(_tauxBrut, majorees);
        valeurs[7].Text = Montant(_tauxNet, majorees);
    }

    /// <summary>
    /// Heures travaillees, suivies des deux corrections qui menent au salaire.
    ///
    /// La solidarite se retire (travaillee, non payee), le ferie chome
    /// s'ajoute (paye, non travaille). Chacun garde sa couleur. Le signe evite
    /// toute ambiguite de lecture.
    /// </summary>
    private static void AfficherTravaille(
        Label cible,
        TimeSpan travaille,
        TimeSpan solidarite,
        TimeSpan ferie,
        TimeSpan conge,
        TimeSpan maladie)
    {
        if (solidarite <= TimeSpan.Zero && ferie <= TimeSpan.Zero && conge <= TimeSpan.Zero && maladie <= TimeSpan.Zero)
        {
            cible.FormattedText = null;
            cible.Text = Durees.Formater(travaille);
            return;
        }

        var texte = new FormattedString();

        texte.Spans.Add(new Span { Text = Durees.Formater(travaille) });

        if (ferie > TimeSpan.Zero)
        {
            texte.Spans.Add(new Span
            {
                Text = $" + ({Durees.Formater(ferie)}) férié",
                TextColor = CouleurFerie
            });
        }

        if (conge > TimeSpan.Zero)
        {
            texte.Spans.Add(new Span
            {
                Text = $" + ({Durees.Formater(conge)}) congé",
                TextColor = CouleurConge
            });
        }

        if (maladie > TimeSpan.Zero)
        {
            texte.Spans.Add(new Span
            {
                Text = $" + ({Durees.Formater(maladie)}) maladie",
                TextColor = CouleurMaladie
            });
        }

        if (solidarite > TimeSpan.Zero)
        {
            texte.Spans.Add(new Span
            {
                Text = $" − ({Durees.Formater(solidarite)}) solidarité",
                TextColor = CouleurSolidarite
            });
        }

        cible.FormattedText = texte;
    }

    /// <summary>Montant calcule sur un equivalent en heures majorees.</summary>

    private static string Montant(decimal? taux, double heures) =>
        taux is null || heures <= 0
            ? "—"
            : $"{(decimal)heures * taux.Value:N2} €";

    /// <summary>Lit un nombre decimal transmis par le serveur, 0 si illisible.</summary>
    private static double EnNombre(string? texte) =>
        double.TryParse(texte, NumberStyles.Any, CultureInfo.InvariantCulture, out var valeur)
            ? valeur
            : 0;

    /// <summary>Les absences s'ajoutent sous les heures, sur fond distinct.</summary>
    private void AjouterAbsences(int congesPris, double congesAcquis, int joursMaladie)
    {
        Tableau.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Tableau.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        // Peut etre un demi-jour (17,5) : on n'affiche pas la decimale inutile.
        var acquis = congesAcquis.ToString("0.#", CultureInfo.GetCultureInfo("fr-FR"));

        AjouterLigneAbsence(4, "Congés", $"{congesPris} / {acquis}");
        AjouterLigneAbsence(5, "Maladie", $"{joursMaladie} j");
    }

    private void AjouterLigneAbsence(int ligne, string libelle, string valeur)
    {
        var texte = new Border
        {
            BackgroundColor = CouleurAbsences,
            Padding = new Thickness(6, 4),
            Content = new Label
            {
                Text = libelle,
                FontSize = 13,
                TextColor = CouleurSecondaire,
                LineBreakMode = LineBreakMode.NoWrap,
                VerticalOptions = LayoutOptions.Center
            }
        };

        Tableau.Children.Add(texte);
        Grid.SetRow(texte, ligne);
        Grid.SetColumn(texte, 0);

        var contenu = new Border
        {
            BackgroundColor = CouleurAbsences,
            Padding = new Thickness(6, 4),
            Content = new Label
            {
                Text = valeur,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                TextColor = CouleurTexte,
                LineBreakMode = LineBreakMode.NoWrap,
                VerticalOptions = LayoutOptions.Center
            }
        };

        Tableau.Children.Add(contenu);
        Grid.SetRow(contenu, ligne);
        Grid.SetColumn(contenu, 1);
    }

    /// <summary>
    /// Salaire moyen mensuel : le montant de l'annee reparti sur douze mois,
    /// aligne a droite sous le tableau.
    /// </summary>
    private void AjouterSalaireMoyen(TimeSpan heuresAnnee)
    {
        Tableau.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        // Salaire contractuel : les montants saisis, sans recalcul. Une moyenne
        // sur l'annee n'aurait de sens que si elle etait complete.
        var brut = _salaireBrut;
        var net = _salaireNet;

        var texte = new FormattedString();

        texte.Spans.Add(new Span
        {
            Text = "Salaire mensuel : ",
            TextColor = CouleurSecondaire
        });

        texte.Spans.Add(new Span
        {
            Text = brut is null ? "— brut  ·  " : $"{brut.Value:N2} € brut  ·  ",
            TextColor = CouleurSecondaire
        });

        // Le net ressort en bleu, comme sur le client Windows.
        texte.Spans.Add(new Span
        {
            Text = net is null ? "— net" : $"{net.Value:N2} € net",
            TextColor = CouleurSupplementaires,
            FontAttributes = FontAttributes.Bold
        });

        var cellule = new Border
        {
            Padding = new Thickness(12, 8),
            Content = new Label
            {
                FormattedText = texte,
                FontSize = 14,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.End,
                LineBreakMode = LineBreakMode.TailTruncation
            }
        };

        Tableau.Children.Add(cellule);
        Grid.SetRow(cellule, Tableau.RowDefinitions.Count - 1);
        Grid.SetColumn(cellule, 0);
        Grid.SetColumnSpan(cellule, 9);
    }

    private async void Fermer_Clicked(object? sender, EventArgs e) => await Navigation.PopModalAsync();

    private static TimeSpan EnDuree(string? texte)
    {
        if (string.IsNullOrWhiteSpace(texte))
        {
            return TimeSpan.Zero;
        }

        var negatif = texte.StartsWith('-');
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
}
