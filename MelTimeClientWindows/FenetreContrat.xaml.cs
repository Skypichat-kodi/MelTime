using System.Globalization;
using System.Windows;
using System.Windows.Input;
using MelTime.Core.Api;
using MelTime.Core.Modeles;

namespace MelTime.ClientWindows;

/// <summary>
/// Fenetre « Mon contrat » : duree hebdomadaire, date de debut et jours de
/// carence. Memes reglages que la page Android du meme nom.
///
/// La duree choisie est reportee sur la fiche client : elle sert aux semaines
/// a venir, pas a celles deja enregistrees. Le mode de carence rejoint les
/// reglages, dans le meme enregistrement que les salaires.
/// </summary>
public partial class FenetreContrat : Window
{
    private readonly ClientApi _api;
    private readonly Client _profil;

    private bool _dateEffacee;

    public FenetreContrat(ClientApi api, Client profil)
    {
        InitializeComponent();

        _api = api;
        _profil = profil;

        SourceInitialized += (_, _) =>
        {
            ThemeSombre.Appliquer(this);
            ThemeSombre.ArrondirCoins(this);
        };

        ChargerListes();
        Loaded += async (_, _) => await ChargerAsync();
    }

    /// <summary>Duree hebdomadaire retenue, en minutes.</summary>
    public int ContratMinutes { get; private set; }

    /// <summary>Date de debut retenue, ou null si elle a ete effacee.</summary>
    public DateOnly? DebutContrat { get; private set; }

    /// <summary>Vrai quand l'utilisateur a valide et que tout est enregistre.</summary>
    public bool Enregistre { get; private set; }

    private void ChargerListes()
    {
        for (var heures = 0; heures <= 60; heures++)
        {
            ChoixHeures.Items.Add(heures);
        }

        for (var minutes = 0; minutes <= 59; minutes++)
        {
            ChoixMinutes.Items.Add(minutes);
        }

        ChoixCarence.Items.Add("Jamais");
        ChoixCarence.Items.Add("À chaque arrêt");
        ChoixCarence.Items.Add("Une fois par an");

        // Jour, mois et annee : un calendrier WPF resterait clair et jurerait
        // avec le theme sombre de la fenetre.
        for (var jour = 1; jour <= 31; jour++)
        {
            ChoixJour.Items.Add(jour);
        }

        foreach (var mois in new[]
                 {
                     "janvier", "février", "mars", "avril", "mai", "juin",
                     "juillet", "août", "septembre", "octobre", "novembre", "décembre"
                 })
        {
            ChoixMois.Items.Add(mois);
        }

        for (var annee = 1970; annee <= DateTime.Today.Year + 1; annee++)
        {
            ChoixAnnee.Items.Add(annee);
        }
    }

    private async Task ChargerAsync()
    {
        ContratMinutes = _profil.ContratHebdomadaireMinutes;
        DebutContrat = _profil.DebutContrat;

        ChoixHeures.SelectedItem = Math.Clamp(_profil.ContratHebdomadaireMinutes / 60, 0, 60);
        ChoixMinutes.SelectedItem = Math.Clamp(_profil.ContratHebdomadaireMinutes % 60, 0, 59);

        AfficherDate(_profil.DebutContrat);

        try
        {
            var reglages = await _api.ReglagesAsync();

            ChoixCarence.SelectedIndex = (int)reglages.Carence switch
            {
                0 => 0,
                2 => 2,
                _ => 1
            };
        }
        catch (Exception)
        {
            // Sans reponse, l'option par defaut reste en place.
            ChoixCarence.SelectedIndex = 1;
        }
    }

    private void BoutonEffacer_Click(object sender, RoutedEventArgs e)
    {
        _dateEffacee = true;
        AfficherDate(null);
    }

    /// <summary>Selectionne la date dans les trois listes, ou les vide.</summary>
    private void AfficherDate(DateOnly? date)
    {
        if (date is { } d)
        {
            ChoixJour.SelectedIndex = d.Day - 1;
            ChoixMois.SelectedIndex = d.Month - 1;
            ChoixAnnee.SelectedItem = d.Year;
        }
        else
        {
            ChoixJour.SelectedIndex = -1;
            ChoixMois.SelectedIndex = -1;
            ChoixAnnee.SelectedIndex = -1;
        }
    }

    /// <summary>Relit la date choisie, ou null si les trois listes ne sont pas remplies.</summary>
    private DateOnly? LireDate()
    {
        if (ChoixJour.SelectedIndex < 0 || ChoixMois.SelectedIndex < 0 || ChoixAnnee.SelectedItem is not int annee)
        {
            return null;
        }

        var mois = ChoixMois.SelectedIndex + 1;
        var jour = Math.Min(ChoixJour.SelectedIndex + 1, DateTime.DaysInMonth(annee, mois));

        return new DateOnly(annee, mois, jour);
    }

    private async void BoutonValider_Click(object sender, RoutedEventArgs e)
    {
        var heures = ChoixHeures.SelectedItem is int h ? h : 0;
        var minutes = ChoixMinutes.SelectedItem is int m ? m : 0;
        var contrat = heures * 60 + minutes;

        var saisie = LireDate();

        DateOnly? debut = saisie ?? (_dateEffacee ? null : _profil.DebutContrat);

        try
        {
            var profil = await _api.EnregistrerProfilAsync(
                debut?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                contrat);

            // Le serveur fait foi : on reprend ce qu'il a retenu.
            ContratMinutes = profil.ContratHebdomadaireMinutes;
            DebutContrat = profil.DebutContrat;

            var reglages = await _api.ReglagesAsync();

            reglages.Carence = ChoixCarence.SelectedIndex switch
            {
                0 => CarenceMaladie.Jamais,
                2 => CarenceMaladie.UneFoisParAn,
                _ => CarenceMaladie.Toujours
            };

            await _api.EnregistrerReglagesAsync(reglages);

            Enregistre = true;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            Dialogue.Informer(this, "MelTime", "Enregistrement impossible : " + ex.Message);
        }
    }

    private void BoutonAnnuler_Click(object sender, RoutedEventArgs e) => Close();

    private void BoutonFermer_Click(object sender, RoutedEventArgs e) => Close();

    private void Fenetre_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    /// <summary>Deplace la fenetre : le panneau fait office de barre de titre.</summary>
    private void ZoneDeplacement_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
