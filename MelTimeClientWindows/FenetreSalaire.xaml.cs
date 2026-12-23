using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MelTime.Core.Agenda;
using MelTime.Core.Api;

namespace MelTime.ClientWindows;

/// <summary>
/// Fenetre « Mon salaire » : les deux montants mensuels saisis, et les prix de
/// l'heure qui en decoulent. Memes reglages que la page Android du meme nom.
///
/// Le taux horaire se calcule sur 151,67 h (35 x 52 / 12), jamais sur le
/// contrat : celui-ci n'est qu'informatif.
/// </summary>
public partial class FenetreSalaire : Window
{
    private readonly ClientApi _api;

    private ReglagesApi _reglages = new();
    private bool _chargement;

    /// <summary>Vrai quand l'utilisateur a valide et que les salaires sont enregistres.</summary>
    public bool Enregistre { get; private set; }

    public FenetreSalaire(ClientApi api)
    {
        InitializeComponent();

        _api = api;

        SourceInitialized += (_, _) =>
        {
            ThemeSombre.Appliquer(this);
            ThemeSombre.ArrondirCoins(this);
        };

        Loaded += async (_, _) => await ChargerAsync();
    }

    private async Task ChargerAsync()
    {
        try
        {
            _chargement = true;

            _reglages = await _api.ReglagesAsync();

            ChampBrut.Text = FormaterMontant(_reglages.SalaireBrut);
            ChampNet.Text = FormaterMontant(_reglages.SalaireNet);
        }
        catch (Exception)
        {
            // Sans salaires enregistres, les champs restent vides.
        }
        finally
        {
            _chargement = false;
            CalculerPrix();
        }
    }

    private void Champ_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_chargement)
        {
            CalculerPrix();
        }
    }

    /// <summary>
    /// Prix de l'heure = salaire mensuel divise par les heures mensualisees
    /// legales, soit 151,67 h. Le contrat du client n'entre pas dans ce calcul.
    /// </summary>
    private void CalculerPrix()
    {
        var heuresMensuelles = Mensualisation.Heures;

        var brut = LireMontant(ChampBrut.Text);
        var net = LireMontant(ChampNet.Text);

        TextePrixBrut.Text = brut is > 0
            ? $"{(decimal)(brut.Value / (decimal)heuresMensuelles):N2} €"
            : "—";

        TextePrixNet.Text = net is > 0
            ? $"{(decimal)(net.Value / (decimal)heuresMensuelles):N2} €"
            : "—";

        // Charges : simple difference entre le brut et le net saisis.
        TexteCharges.Text = brut is > 0 && net is > 0
            ? $"{brut.Value - net.Value:N2} €"
            : "—";
    }

    private async void BoutonValider_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // La carence fait partie des memes reglages : la conserver, sinon
            // l'enregistrement des salaires la remettrait a sa valeur par defaut.
            _reglages.SalaireBrut = LireMontant(ChampBrut.Text);
            _reglages.SalaireNet = LireMontant(ChampNet.Text);

            await _api.EnregistrerReglagesAsync(_reglages);

            Enregistre = true;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            Dialogue.Informer(this, "MelTime", "Salaires non enregistrés : " + ex.Message);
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

    private static decimal? LireMontant(string texte)
    {
        var propre = texte.Replace(" ", string.Empty).Replace(",", ".");

        return decimal.TryParse(propre, NumberStyles.Any, CultureInfo.InvariantCulture, out var valeur)
            ? valeur
            : null;
    }

    private static string FormaterMontant(decimal? montant) =>
        montant is null ? string.Empty : montant.Value.ToString("0.00", CultureInfo.InvariantCulture);
}
