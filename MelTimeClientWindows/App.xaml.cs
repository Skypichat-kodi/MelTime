using System.Windows;
using MelTime.Core.Api;
using MelTime.Core.Modeles;

namespace MelTime.ClientWindows;

/// <summary>
/// Demarrage du client : tente de reprendre la session enregistree,
/// et ne demande les identifiants que si necessaire.
///
/// Le meme enchainement sert au demarrage et au retour apres deconnexion :
/// une seule logique, donc un seul comportement a connaitre.
/// </summary>
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Une exception non geree fermait l'application et faisait perdre
        // la saisie en cours. On l'affiche, et on laisse la fenetre en vie.
        DispatcherUnhandledException += (_, arguments) =>
        {
            MessageBox.Show(
                "Une erreur inattendue est survenue :" + Environment.NewLine + Environment.NewLine
                + arguments.Exception,
                "MelTime",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            arguments.Handled = true;
        };

        await DemarrerCycleAsync();
    }

    /// <summary>
    /// Signale que le service ne repond pas et propose de reessayer.
    /// Retourne vrai des qu'il repond, faux si l'utilisateur renonce.
    ///
    /// Sans cela, un service arrete renvoyait vers la fenetre de connexion :
    /// on pouvait croire que le client refusait de demarrer.
    /// </summary>
    private static async Task<bool> AttendreServeurAsync(ClientApi api, string adresse)
    {
        while (true)
        {
            var reessayer = Dialogue.Confirmer(
                null,
                "Service injoignable",
                "Le service MelTime ne repond pas a l'adresse " + adresse + "."
                + Environment.NewLine + Environment.NewLine
                + "Verifiez qu'il est demarre, puis choisissez Reessayer."
                + Environment.NewLine
                + "Annuler mene a la fenetre de connexion, ou l'adresse peut etre corrigee.",
                "Reessayer");

            if (!reessayer)
            {
                return false;
            }

            if (await api.EtatAsync())
            {
                return true;
            }
        }
    }

    /// <summary>
    /// Reprend la session si elle est valide, sinon demande les identifiants,
    /// puis ouvre la feuille de temps. Utilise au demarrage et apres deconnexion.
    /// </summary>
    public async Task DemarrerCycleAsync()
    {
        try
        {
            var session = SessionLocale.Charger();
            var api = new ClientApi(session.AdresseServeur) { Jeton = session.Jeton };

            Client? profil = null;
            string? messageDemarrage = null;

            if (!string.IsNullOrEmpty(session.Jeton))
            {
                // On interroge d'abord l'etat du serveur : sans cela, un serveur
                // eteint faisait attendre l'expiration du delai avant que la
                // fenetre de connexion n'apparaisse, comme si rien ne se passait.
                if (!await api.EtatAsync())
                {
                    // Le service est peut-etre simplement arrete : on propose de
                    // reessayer plutot que de renvoyer vers la connexion. Le jeton
                    // n'est pas efface : si le service redemarre, la session reste
                    // valable.
                    if (!await AttendreServeurAsync(api, session.AdresseServeur))
                    {
                        api.Jeton = null;
                        messageDemarrage = "Serveur hors ligne ou inaccessible.";
                    }
                }

                if (!string.IsNullOrEmpty(api.Jeton))
                {
                    try
                    {
                        profil = await api.ProfilAsync();
                    }
                    catch (Exception)
                    {
                        // Jeton expire ou compte desactive : on repasse par la connexion.
                        api.Jeton = null;
                        session.EffacerJeton();
                    }
                }
                }

            if (profil is null)
            {
                var connexion = new FenetreConnexion(session, messageDemarrage);

                if (connexion.ShowDialog() != true || connexion.Profil is null)
                {
                    Shutdown();
                    return;
                }

                profil = connexion.Profil;

                // L'adresse du serveur a pu changer pendant la connexion :
                // a la premiere installation, elle valait encore l'adresse
                // par defaut, et la feuille de temps interrogeait le mauvais
                // port jusqu'a la reconnexion suivante.
                api.Dispose();
                api = new ClientApi(session.AdresseServeur) { Jeton = session.Jeton };
            }

            var principale = new FenetrePrincipale(api, session, profil);
            MainWindow = principale;
            principale.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Impossible de démarrer MelTime :" + Environment.NewLine + ex.Message,
                "MelTime",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown();
        }
    }
}
