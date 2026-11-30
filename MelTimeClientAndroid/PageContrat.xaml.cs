using MelTime.Core.Api;
using MelTime.Core.Modeles;

namespace MelTimeClientAndroid;

/// <summary>
/// Contrat hebdomadaire et date d'arrivee.
///
/// Deux listes plutot qu'un champ libre : sur un telephone, eviter le clavier
/// pour une valeur qui se choisit parmi quelques dizaines est plus rapide et
/// sans faute de frappe.
///
/// La date de debut part directement sur le serveur : elle conditionne le
/// calcul du solde, qui doit ignorer les semaines anterieures a l'arrivee.
/// </summary>
public partial class PageContrat : ContentPage
{
    private readonly ClientApi _api;
    private readonly Client _profil;
    private readonly TaskCompletionSource<int?> _resultat;

    private bool _dateEffacee;

    /// <summary>Vrai une fois la carence lue : evite d'enregistrer au chargement.</summary>
    private bool _carenceChargee;

    public PageContrat(ClientApi api, Client profil, TaskCompletionSource<int?> resultat)
    {
        InitializeComponent();

        _api = api;
        _profil = profil;
        _resultat = resultat;

        for (var heures = 0; heures <= 60; heures++)
        {
            ChoixHeures.Items.Add(heures.ToString());
        }

        for (var minutes = 0; minutes < 60; minutes += 5)
        {
            ChoixMinutes.Items.Add(minutes.ToString("00"));
        }

        var valeur = Math.Max(0, profil.ContratHebdomadaireMinutes);

        ChoixHeures.SelectedIndex = Math.Min(60, valeur / 60);
        ChoixMinutes.SelectedIndex = Math.Min(11, (valeur % 60) / 5);

        ChampDebut.Date = profil.DebutContrat?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;

        ChoixCarence.Items.Add("Jamais");
        ChoixCarence.Items.Add("À chaque arrêt");
        ChoixCarence.Items.Add("Une fois par an");
        ChoixCarence.SelectedIndex = 1;

        Loaded += async (_, _) => await ChargerCarenceAsync();
    }

    /// <summary>
    /// Enregistre des que le choix change : l'utilisateur n'a pas a valider
    /// la page entiere pour cela.
    /// </summary>
    private async void Carence_Changee(object? sender, EventArgs e)
    {
        // Ignore la selection posee au chargement.
        if (_carenceChargee)
        {
            await EnregistrerCarenceAsync();
        }
    }

    /// <summary>Quatre elements en ligne : le paysage suffit largement.</summary>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        OrientationEcran.Paysage();
    }

    /// <summary>Reprend le mode de carence enregistre pour ce client.</summary>
    private async Task ChargerCarenceAsync()
    {
        try
        {
            var reglages = await _api.ReglagesAsync();

            ChoixCarence.SelectedIndex = (int)reglages.Carence switch
            {
                0 => 0,
                2 => 2,
                _ => 1
            };

            _carenceChargee = true;
        }
        catch (Exception)
        {
            // Sans reponse, l'option par defaut reste en place.
        }
    }

    /// <summary>Retire la date : le solde repart alors de la premiere semaine saisie.</summary>
    private void EffacerDebut_Clicked(object? sender, EventArgs e)
    {
        _dateEffacee = true;
        ChampDebut.Date = DateTime.Today;
        _profil.DebutContrat = null;
    }

    private async void Valider_Clicked(object? sender, EventArgs e)
    {
        await EnregistrerDebutAsync();
        await EnregistrerCarenceAsync();

        await Navigation.PopModalAsync();
        _resultat.TrySetResult(ContratChoisi());
    }

    /// <summary>
    /// Envoie la date au serveur, si elle a change. La date par defaut du
    /// selecteur n'est envoyee que si l'utilisateur a touche a la ligne.
    /// </summary>
    private async Task EnregistrerDebutAsync()
    {
        DateOnly? nouvelle = _dateEffacee ? null : DateOnly.FromDateTime(ChampDebut.Date ?? DateTime.Today);

        var contrat = ContratChoisi();

        // Rien a envoyer si ni la date ni le contrat n'ont change.
        if (nouvelle == _profil.DebutContrat && contrat == _profil.ContratHebdomadaireMinutes)
        {
            return;
        }

        try
        {
            var profil = await _api.EnregistrerProfilAsync(
                nouvelle?.ToString(SemaineApi.FormatDate, System.Globalization.CultureInfo.InvariantCulture),
                ContratChoisi());

            _profil.DebutContrat = profil.DebutContrat;
            _profil.ContratHebdomadaireMinutes = profil.ContratHebdomadaireMinutes;
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("MelTime", "Date non enregistrée : " + ex.Message, "Compris");
        }
    }

    /// <summary>Contrat choisi dans les deux listes, en minutes.</summary>
    private int ContratChoisi()
    {
        var heures = ChoixHeures.SelectedIndex < 0 ? 0 : ChoixHeures.SelectedIndex;
        var minutes = ChoixMinutes.SelectedIndex < 0 ? 0 : ChoixMinutes.SelectedIndex * 5;

        return heures * 60 + minutes;
    }

    /// <summary>
    /// Enregistre le mode de carence. Il rejoint les salaires dans les
    /// reglages du client, et sert au calcul des arrets maladie.
    /// </summary>
    private async Task EnregistrerCarenceAsync()
    {
        try
        {
            var reglages = await _api.ReglagesAsync();

            reglages.Carence = ChoixCarence.SelectedIndex switch
            {
                0 => CarenceMaladie.Jamais,
                2 => CarenceMaladie.UneFoisParAn,
                _ => CarenceMaladie.Toujours
            };

            await _api.EnregistrerReglagesAsync(reglages);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("MelTime", "Carence non enregistrée : " + ex.Message, "Compris");
        }
    }

    private async void Annuler_Clicked(object? sender, EventArgs e)
    {
        await Navigation.PopModalAsync();
        _resultat.TrySetResult(null);
    }
}
