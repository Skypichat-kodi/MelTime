using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MelTime.Core;
using MelTime.Core.Agenda;
using MelTime.Core.Api;
using MelTime.Core.Modeles;
using MelTime.Core.Impression;

namespace MelTime.ClientWindows;

/// <summary>
/// Feuille de temps hebdomadaire : sept jours, quatre horaires par jour,
/// total de la semaine et heures supplementaires.
/// Les totaux affiches sont calcules localement pour repondre instantanement,
/// mais le serveur recalcule tout a l'enregistrement : c'est lui qui fait foi.
/// </summary>
public partial class FenetrePrincipale : Window
{
    private static readonly string[] NomsJours =
    {
        "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi", "Dimanche"
    };

    /// <summary>Fond legerement plus clair des lignes paires, pour guider l'oeil.</summary>
    private static readonly Brush FondLigneAlternee = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));

    /// <summary>
    /// Jour ferie : rouge sombre mais franc.
    /// Sur un fond a #1B1B1B, un rouge trop desature ne se distingue pas.
    /// </summary>
    private static readonly Brush FondFerie = new SolidColorBrush(Color.FromRgb(0x5A, 0x2B, 0x2B));

    /// <summary>
    /// Samedi et dimanche : vert sapin. Teinte froide, nettement distincte
    /// du rouge des feries, et assez soutenue pour se voir sur fond noir.
    /// </summary>
    private static readonly Brush FondWeekend = new SolidColorBrush(Color.FromRgb(0x2A, 0x52, 0x38));

    /// <summary>Cases de chaque ligne, conservees pour pouvoir les recolorier
    /// a chaque changement de semaine (les feries dependent de l'annee affichee).</summary>
    private readonly List<Border>[] _cellulesJour = Enumerable.Range(0, 7).Select(_ => new List<Border>()).ToArray();

    /// <summary>Recupere une couleur de la palette definie dans App.xaml.</summary>
    private static Brush Palette(string cle) =>
        Application.Current.TryFindResource(cle) as Brush ?? Brushes.Gray;

    private readonly ClientApi _api;
    private readonly SessionLocale _session;

    private readonly SelecteurHeure[] _arrivees = new SelecteurHeure[7];
    private readonly SelecteurHeure[] _pausesDebut = new SelecteurHeure[7];
    private readonly SelecteurHeure[] _pausesFin = new SelecteurHeure[7];
    private readonly SelecteurHeure[] _departs = new SelecteurHeure[7];
    private readonly TextBlock[] _etiquettesJours = new TextBlock[7];

    /// <summary>Total de la semaine, sous la colonne « Travaille ».</summary>
    private TextBlock _totalTravaille = null!;

    /// <summary>Heures de chaque periode, pour le precalcul des salaires.</summary>
    private TimeSpan _heuresSemaine;
    private TimeSpan _heuresMois;
    private TimeSpan _heuresAnnee;

    // Equivalent en heures non majorees : les majorations des heures
    // supplementaires et du dimanche y sont deja integrees. C'est cette
    // quantite qui produit les salaires affiches.
    private double _majoreesSemaine;
    private double _majoreesMois;
    private double _majoreesAnnee;

    // Heures de solidarite comprises dans chaque periode : elles sont
    // travaillees, donc affichees, mais retirees des salaires.
    private TimeSpan _solidariteSemaine;
    private TimeSpan _solidariteMois;
    private TimeSpan _solidariteAnnee;

    // Heures de ferie chome : payees, mais pas travaillees.
    private TimeSpan _ferieSemaine;
    private TimeSpan _ferieMois;
    private TimeSpan _ferieAnnee;

    // Heures de conge paye : payees, mais pas travaillees.
    private TimeSpan _congeSemaine;
    private TimeSpan _congeMois;
    private TimeSpan _congeAnnee;

    // Heures d'arret maladie pris en charge : payees, mais pas travaillees.
    private TimeSpan _maladieSemaine;
    private TimeSpan _maladieMois;
    private TimeSpan _maladieAnnee;

    /// <summary>Couleur de la solidarite, partagee avec la pastille de la colonne DIF.</summary>
    private static readonly Color CouleurSolidarite = Color.FromRgb(0xFF, 0xA5, 0x00);

    /// <summary>Couleur des jours feries chomes, comme la pastille de la colonne DIF.</summary>
    private static readonly Color CouleurFerie = Color.FromRgb(0x8E, 0x5B, 0xC8);

    /// <summary>Couleur des conges payes, comme la pastille de la colonne DIF.</summary>
    private static readonly Color CouleurConge = Color.FromRgb(0x00, 0x78, 0xD4);

    /// <summary>Couleur des arrets maladie, comme la pastille de la colonne DIF.</summary>
    private static readonly Color CouleurMaladie = Color.FromRgb(0xFF, 0x5B, 0x5B);

    /// <summary>Pastilles d'etat, une par jour et par type d'absence.</summary>
    private readonly Ellipse[] _pastillesMaladie = new Ellipse[7];
    private readonly Ellipse[] _pastillesConge = new Ellipse[7];
    private readonly Ellipse[] _pastillesSolidarite = new Ellipse[7];

    private readonly bool[] _estMaladie = new bool[7];
    private readonly bool[] _estConge = new bool[7];
    private readonly bool[] _estSolidarite = new bool[7];

    /// <summary>Couleurs des pastilles : ligne 0 = maladie, ligne 1 = conge.</summary>
    private readonly Color[,] _couleursPastilles = new Color[3, 7];
    private readonly TextBlock[] _travaille = new TextBlock[7];

    private SemaineApi _semaine = new();
    private bool _suspendu;
    private bool _modifie;
    private bool _coherent = true;
    private bool _erreurAffichee;

    /// <summary>Vrai lorsque la fenetre se ferme pour revenir a la connexion,
    /// et non pour quitter l'application.</summary>
    private bool _retourALaConnexion;

    /// <summary>Reglages personnels : salaires, et drapeau pour eviter les enregistrements en boucle.</summary>
    private ReglagesApi _reglages = new();
    private bool _chargementReglages;
    private bool _salairesModifies;

    public FenetrePrincipale(ClientApi api, SessionLocale session, Client profil)
    {
        InitializeComponent();

        _api = api;
        _session = session;
        Profil = profil;

        _contratFiche = profil.ContratHebdomadaireMinutes;

        TexteUtilisateur.Text = $"{profil.Prenom} {profil.Nom}";

        // Meme source que le serveur : la version inscrite dans l'assembly.
        TexteVersion.Text = $"version {VersionApplication.Lire(typeof(FenetrePrincipale).Assembly)}";

        TexteDebutContrat.Text = profil.DebutContrat is { } debut
            ? $"Début : {debut:dd/MM/yyyy}"
            : "Début : non renseigné";

        SourceInitialized += (_, _) =>
        {
            ThemeSombre.Appliquer(this);
            ThemeSombre.ArrondirCoins(this);
        };

        ConstruireGrille();
        RemplirContrat();

        Loaded += async (_, _) =>
        {
            await ChargerSemaineCouranteAsync();
            await ChargerReglagesAsync();
            await AccueillirAsync();
        };

        Closed += (_, _) =>
        {
            // Fermer la feuille de temps quitte l'application, sauf si l'on
            // se deconnecte : dans ce cas la fenetre de connexion reprend.
            if (!_retourALaConnexion)
            {
                Application.Current.Shutdown();
            }
        };
    }

    public Client Profil { get; }

    /// <summary>
    /// Contrat de la fiche client, tenu a jour : le changer dans la barre le
    /// reporte ici, sans quoi le taux horaire resterait celui du demarrage.
    /// </summary>
    private int _contratFiche;

    /// <summary>L'accueil n'est propose qu'une fois par session.</summary>
    private bool _accueilFait;

    /// <summary>Les calendriers ne sont proposes qu'une seule fois.</summary>
    private bool _calendriersProposes;

    /// <summary>
    /// Accompagne un client qui decouvre l'application : sans salaires ni
    /// horaires types, les calculs resteraient vides sans qu'il comprenne
    /// pourquoi. On le mene donc directement la ou il faut saisir.
    /// </summary>
    private async Task AccueillirAsync()
    {
        if (_accueilFait)
        {
            return;
        }

        _accueilFait = true;

        // Les calendriers ne sont proposes qu'une fois les salaires enregistres :
        // sans eux, les calculs de gains resteraient vides.
        if (!await DemanderSalairesAsync())
        {
            return;
        }

        await DemanderCalendriersAsync();
    }

    /// <summary>
    /// Propose la saisie des salaires. Retourne vrai s'ils sont deja
    /// renseignes ; sinon, l'utilisateur doit les saisir puis enregistrer.
    /// </summary>
    private async Task<bool> DemanderSalairesAsync()
    {
        try
        {
            var reglages = await _api.ReglagesAsync();

            if (SalaireComplet(reglages))
            {
                return true;
            }

            Dialogue.Informer(this,
                "Bienvenue dans MelTime",
                "Commencez par vos salaires, dans la zone « Tarifs horaires » ci-dessous. "
                + "Les montants brut et net servent à calculer ce que vous gagnez, "
                + "sur la semaine comme sur l'année." + Environment.NewLine + Environment.NewLine
                + "Ils restent sur votre compte et ne sont visibles par personne d'autre.");

            ChampSalaireBrut.Focus();

            return false;
        }
        catch (Exception)
        {
            // Un accueil rate ne doit pas empecher d'utiliser l'application.
            return false;
        }
    }

    private static bool SalaireComplet(ReglagesApi reglages) =>
        reglages.SalaireBrut is > 0 && reglages.SalaireNet is > 0;

    /// <summary>
    /// Apres un enregistrement, propose les calendriers si les salaires sont
    /// desormais complets et qu'aucun horaire type n'existe encore. Une seule
    /// fois : l'utilisateur reste libre de refuser.
    /// </summary>
    private async Task ProposerCalendriersSiBesoinAsync()
    {
        if (_calendriersProposes)
        {
            return;
        }

        try
        {
            if (!SalaireComplet(await _api.ReglagesAsync()))
            {
                return;
            }
        }
        catch (Exception)
        {
            return;
        }

        _calendriersProposes = true;

        await DemanderCalendriersAsync();
    }

    private async Task DemanderCalendriersAsync()
    {
        try
        {            var types = await _api.HorairesDefautAsync();

            // Un modele suffit : il doit etre actif et porter au moins une journee.
            var renseigne = types.Modeles.Any(m => m.Actif && m.Jours.Any(j => !string.IsNullOrWhiteSpace(j.Arrivee)));

            if (renseigne)
            {
                return;
            }

            var accepte = Dialogue.Confirmer(this,
                "Vos horaires habituels",
                "Définissez maintenant vos horaires habituels." + Environment.NewLine + Environment.NewLine
                + "Ils préremplissent automatiquement vos semaines et alimentent les calculs d'heures. "
                + "Vous pouvez créer jusqu'à cinq modèles qui alternent d'une semaine à l'autre.");

            if (!accepte)
            {
                return;
            }

            var fenetre = new FenetreHorairesDefaut(_api);
            fenetre.ShowDialog();

            await ChargerSemaineAsync(_semaine.AnneeIso, _semaine.Numero);
        }
        catch (Exception)
        {
            // Idem : l'accueil ne doit rien bloquer.
        }
    }

    private int ContratMinutes =>
        (ChoixContratHeures.SelectedItem is int heures ? heures : 35) * 60
        + (ChoixContratMinutes.SelectedItem is int minutes ? minutes : 0);

    // ------------------------------------------------------------------
    // Construction de la grille
    // ------------------------------------------------------------------

    private void ConstruireGrille()
    {
        GrilleJours.RowDefinitions.Clear();
        GrilleJours.ColumnDefinitions.Clear();

        GrilleJours.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });

        // Colonne des marques maladie et conge, juste apres le nom du jour :
        // l'etat de la journee se lit avant ses horaires.
        GrilleJours.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });

        for (var index = 0; index < 4; index++)
        {
            GrilleJours.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        GrilleJours.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });

        GrilleJours.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });

        var entetes = new[] { "Jour", "DIF", "Arrivée", "Pause début", "Pause fin", "Départ", "Travaillé", string.Empty };

        GrilleJours.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (var colonne = 0; colonne < entetes.Length; colonne++)
        {
            // La colonne « Travaille » est mise en avant : c'est le resultat
            // du calcul, la seule colonne que l'utilisateur ne saisit pas.
            var estTravaille = colonne == 6;

            var texte = new TextBlock
            {
                Text = entetes[colonne],
                FontWeight = FontWeights.Bold,
                FontSize = 13,
                Foreground = estTravaille ? Palette("Accent") : Palette("Texte"),
                VerticalAlignment = VerticalAlignment.Center
            };

            // L'en-tete « DIF » surmonte deux pastilles centrees : il doit
            // l'etre aussi.
            if (colonne == 1)
            {
                texte.HorizontalAlignment = HorizontalAlignment.Center;
                texte.TextAlignment = TextAlignment.Center;
            }

            var entete = Cellule(texte, new Thickness(10, 9, 8, 9));
            entete.Background = Palette("SurfaceSurvol");
            entete.BorderThickness = new Thickness(0, 0, 1, 1);

            Grid.SetRow(entete, 0);
            Grid.SetColumn(entete, colonne);
            GrilleJours.Children.Add(entete);
        }

        for (var jour = 0; jour < 7; jour++)
        {
            GrilleJours.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });

            var ligne = jour + 1;
            var fond = jour % 2 == 1 ? FondLigneAlternee : Brushes.Transparent;

            _etiquettesJours[jour] = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = FontWeights.SemiBold,
                Foreground = Palette("Texte")
            };

            // Deux pastilles dans leur propre colonne : grises au repos,
            // colorees quand la journee est marquee. Un clic bascule l'etat.
            _pastillesMaladie[jour] = CreerPastille("Arrêt maladie", Color.FromRgb(0xFF, 0x5B, 0x5B), index: jour, type: 0);
            _pastillesConge[jour] = CreerPastille("Congé payé", Color.FromRgb(0x00, 0x78, 0xD4), index: jour, type: 1);
            _pastillesSolidarite[jour] = CreerPastille("Journée de solidarité", CouleurSolidarite, index: jour, type: 2);

            var celluleMarques = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            celluleMarques.Children.Add(_pastillesMaladie[jour]);
            celluleMarques.Children.Add(_pastillesConge[jour]);
            celluleMarques.Children.Add(_pastillesSolidarite[jour]);

            AjouterCellule(ligne, 1, celluleMarques, new Thickness(6, 4, 6, 4), fond, HorizontalAlignment.Center);

            // La colonne du nom ne porte plus que le jour et sa date.
            var celluleJour = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            celluleJour.Children.Add(_etiquettesJours[jour]);

            AjouterCellule(ligne, 0, celluleJour, new Thickness(10, 4, 8, 4), fond);

            _arrivees[jour] = AjouterSelecteur(ligne, 2, fond);
            _pausesDebut[jour] = AjouterSelecteur(ligne, 3, fond);
            _pausesFin[jour] = AjouterSelecteur(ligne, 4, fond);
            _departs[jour] = AjouterSelecteur(ligne, 5, fond);

            _travaille[jour] = new TextBlock
            {
                Text = "—",
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Palette("Texte")
            };

            // Alignement explicitement transmis : AjouterCellule applique sinon
            // Stretch, qui annule le centrage demande ci-dessus.
            AjouterCellule(ligne, 6, _travaille[jour], new Thickness(6, 4, 6, 4), fond, HorizontalAlignment.Center);

            var croix = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 0 0 L 9 9 M 9 0 L 0 9"),
                Stroke = Palette("Erreur"),
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var boutonEffacer = new Button
            {
                Content = croix,
                Width = 28,
                Height = 24,
                Padding = new Thickness(0),
                Style = Application.Current.TryFindResource("BoutonFantome") as Style,
                ToolTip = "Effacer cette journée"
            };

            // Copie locale indispensable : dans une boucle « for », la variable
            // est unique et capturee par reference. Sans cette copie, les sept
            // gestionnaires recevraient la valeur finale (7), hors du tableau.
            var indexJour = jour;
            boutonEffacer.Click += (_, _) => EffacerJour(indexJour);

            AjouterCellule(ligne, 7, boutonEffacer, new Thickness(8, 4, 8, 4), fond, HorizontalAlignment.Center);
        }

        // Ligne de total, dans la continuite de la colonne « Travaille » :
        // le total de la semaine se lit sous les valeurs qui le composent.
        GrilleJours.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _totalTravaille = new TextBlock
        {
            Text = "—",
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            Foreground = Palette("Accent"),
            Margin = new Thickness(0, 10, 0, 4),
            ToolTip = "Total de la semaine"
        };

        AjouterCellule(8, 6, _totalTravaille, new Thickness(6, 4, 6, 4), Brushes.Transparent, HorizontalAlignment.Center);

        // Legende, dans la place libre sous la colonne des jours.
        var legende = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        legende.Children.Add(PastilleLegende(Color.FromRgb(0xFF, 0x5B, 0x5B), "maladie"));
        legende.Children.Add(PastilleLegende(Color.FromRgb(0x00, 0x78, 0xD4), "congé"));
        legende.Children.Add(PastilleLegende(CouleurSolidarite, "solidarité"));

        // L'alignement doit etre transmis : AjouterCellule applique sinon
        // Stretch, qui annule le centrage demande sur le panneau.
        AjouterCellule(8, 0, legende, new Thickness(10, 4, 8, 4), Brushes.Transparent, HorizontalAlignment.Center);

        // La legende occupe la largeur des colonnes « Jour » et « DIF » :
        // elle decrit les deux pastilles qui les surmontent.
        if (GrilleJours.Children[^1] is Border celluleLegende)
        {
            Grid.SetColumnSpan(celluleLegende, 2);
        }
    }

    /// <summary>Petite pastille de legende, non cliquable.</summary>
    private static StackPanel PastilleLegende(Color couleur, string libelle)
    {
        var groupe = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 16, 0)
        };

        groupe.Children.Add(new Ellipse
        {
            Width = 9,
            Height = 9,
            Fill = new SolidColorBrush(couleur),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 5, 0)
        });

        groupe.Children.Add(new TextBlock
        {
            Text = libelle,
            FontSize = 11,
            Foreground = Palette("TexteSecondaire"),
            VerticalAlignment = VerticalAlignment.Center
        });

        return groupe;
    }

    private SelecteurHeure AjouterSelecteur(int ligne, int colonne, Brush fond)
    {
        var selecteur = new SelecteurHeure
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Width = 112,
            Margin = new Thickness(0, 4, 0, 4)
        };

        selecteur.HeureModifiee += SurHeureModifiee;

        AjouterCellule(ligne, colonne, selecteur, new Thickness(8, 0, 8, 0), fond, HorizontalAlignment.Center);

        return selecteur;
    }

    private void AjouterCellule(
        int ligne,
        int colonne,
        UIElement contenu,
        Thickness marge,
        Brush fond,
        HorizontalAlignment alignement = HorizontalAlignment.Stretch)
    {
        var cellule = Cellule(contenu, marge);
        cellule.Background = fond;

        if (contenu is FrameworkElement element)
        {
            element.HorizontalAlignment = alignement;
        }

        cellule.HorizontalAlignment = HorizontalAlignment.Stretch;

        Grid.SetRow(cellule, ligne);
        Grid.SetColumn(cellule, colonne);
        GrilleJours.Children.Add(cellule);

        // ligne 1 = lundi (index 0) : on memorise pour le recoloriage.
        // La ligne du total (8) n'appartient a aucun jour : elle reste
        // transparente et n'a pas a figurer dans ce suivi.
        if (ligne >= 1 && ligne <= 7)
        {
            _cellulesJour[ligne - 1].Add(cellule);
        }
    }

    private static Border Cellule(UIElement contenu, Thickness marge)
    {
        // La marge passe sur le contenu, et non sur le Border : le trait de fin
        // de mois doit pouvoir couvrir toute la largeur de la cellule.
        if (contenu is FrameworkElement element)
        {
            element.Margin = marge;
        }

        var soulignement = new System.Windows.Shapes.Rectangle
        {
            Height = 3,
            VerticalAlignment = VerticalAlignment.Bottom,
            Fill = Brushes.Transparent
        };

        var grille = new Grid();
        grille.Children.Add(contenu);
        grille.Children.Add(soulignement);

        return new Border
        {
            BorderBrush = Palette("Bordure"),
            BorderThickness = new Thickness(0, 0, 1, 1),
            Child = grille,
            Tag = soulignement
        };
    }

    private void RemplirContrat()
    {
        _suspendu = true;

        for (var heures = 0; heures <= 60; heures++)
        {
            ChoixContratHeures.Items.Add(heures);
        }

        for (var minutes = 0; minutes <= 59; minutes++)
        {
            ChoixContratMinutes.Items.Add(minutes);
        }

        _suspendu = false;
    }

    private void RemplirAnnees(int anneeCourante)
    {
        for (var annee = anneeCourante - 3; annee <= anneeCourante + 1; annee++)
        {
            ChoixAnnee.Items.Add(annee);
        }
    }

    private void RemplirSemaines(int anneeIso, int numero)
    {
        ChoixSemaine.Items.Clear();

        var total = SemaineTravail.SemainesDansLAnnee(anneeIso);

        for (var semaine = 1; semaine <= total; semaine++)
        {
            ChoixSemaine.Items.Add(semaine);
        }

        ChoixSemaine.SelectedItem = Math.Min(numero, total);
    }

    // ------------------------------------------------------------------
    // Chargement et affichage
    // ------------------------------------------------------------------

    private async Task ChargerSemaineCouranteAsync()
    {
        var (anneeIso, numero) = SemaineTravail.SemaineIsoDe(DateOnly.FromDateTime(DateTime.Today));

        _suspendu = true;
        RemplirAnnees(anneeIso);
        ChoixAnnee.SelectedItem = anneeIso;
        RemplirSemaines(anneeIso, numero);
        _suspendu = false;

        await ChargerSemaineAsync(anneeIso, numero);
    }

    private async Task ChargerSemaineAsync(int anneeIso, int numero)
    {
        try
        {
            TexteStatut.Text = "Chargement…";

            _semaine = await _api.ChargerSemaineAsync(anneeIso, numero);
            AfficherSemaine();
            await ChargerTotalMoisAsync();
        }
        catch (UnauthorizedAccessException)
        {
            SignalerSessionExpiree();
        }
        catch (Exception ex)
        {
            TexteStatut.Text = "Chargement impossible";
            AfficherBandeau("Impossible de charger la semaine : " + ex.Message);
        }
    }

    private void AfficherSemaine()
    {
        // try/finally indispensable : sans lui, la moindre exception laisserait
        // _suspendu a true, et plus aucune modification ne reactiverait le bouton.
        _suspendu = true;

        try
        {
            for (var jour = 0; jour < 7; jour++)
            {
                var donnee = jour < _semaine.Jours.Count ? _semaine.Jours[jour] : null;

                _arrivees[jour].Heure = EnHeure(donnee?.Arrivee);
                _pausesDebut[jour].Heure = EnHeure(donnee?.PauseDebut);
                _pausesFin[jour].Heure = EnHeure(donnee?.PauseFin);
                _departs[jour].Heure = EnHeure(donnee?.Depart);
                _travaille[jour].Text = donnee?.Travaille ?? "—";

                // Arret non pris en charge : les horaires restent affiches,
                // mais le resultat du jour passe en gris.
                if (donnee?.MaladieNonPayee == true)
                {
                    _travaille[jour].Foreground = Palette("TexteSecondaire");
                    _travaille[jour].ToolTip = "Arrêt non pris en charge par l'employeur";
                }
                else
                {
                    _travaille[jour].Foreground = Palette("Texte");
                    _travaille[jour].ToolTip = null;
                }

                var date = "  ";
                if (donnee is not null
                    && DateOnly.TryParseExact(donnee.Date, SemaineApi.FormatDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var valeur))
                {
                    date = valeur.ToString("dd/MM", CultureInfo.InvariantCulture);
                }

                _etiquettesJours[jour].Text = $"{NomsJours[jour]}   {date}";

                var maladie = donnee?.Maladie ?? false;
                var conge = donnee?.Conge ?? false;

                _estMaladie[jour] = maladie;
                _estConge[jour] = conge;
                  _estSolidarite[jour] = donnee?.Solidarite ?? false;

                RafraichirPastilles(jour);

                _etiquettesJours[jour].Foreground = maladie
                    ? Palette("Erreur")
                    : conge ? Palette("Accent") : Palette("Texte");
            }

            ChoixContratHeures.SelectedItem = Math.Clamp(_semaine.ContratHebdomadaireMinutes / 60, 0, 60);
            ChoixContratMinutes.SelectedItem = Math.Clamp(_semaine.ContratHebdomadaireMinutes % 60, 0, 59);

            SynchroniserNavigation();
        }
        finally
        {
            _suspendu = false;
        }

        MettreAJourTotaux();
        ColorerJours();
        AfficherPeriode();
        MarquerModifie(false);
    }

    /// <summary>
    /// Colore le fond de chaque ligne selon la nature du jour :
    /// ferie, week-end, ou simple alternance. Appele a chaque affichage
    /// de semaine, car les feries dependent de l'annee.
    /// </summary>
    private void ColorerJours()
    {
        for (var jour = 0; jour < 7; jour++)
        {
            // Le caractere ferie vient desormais du serveur : plus aucun calcul
            // local, donc plus rien a reimplementer dans un futur client Android.
            var donnee = jour < _semaine.Jours.Count ? _semaine.Jours[jour] : null;
            var ferie = donnee?.Ferie ?? false;

            // Dernier jour du mois : le lendemain change de mois. On le souligne
            // d'un trait epais, ce qui rend lisible une semaine a cheval sur
            // deux mois (le 30 novembre suivi du 1er decembre, par exemple).
            var dernierDuMois = false;

            if (donnee is not null
                && DateOnly.TryParseExact(donnee.Date, SemaineApi.FormatDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                dernierDuMois = date.AddDays(1).Month != date.Month;
            }

            // Le ferie prime sur le week-end : le 25 decembre un samedi
            // reste signale comme ferie, pas comme simple samedi.
            Brush fond;

            if (ferie)
            {
                fond = FondFerie;
            }
            else if (jour >= 5)
            {
                fond = FondWeekend;
            }
            else
            {
                fond = jour % 2 == 1 ? FondLigneAlternee : Brushes.Transparent;
            }

            foreach (var cellule in _cellulesJour[jour])
            {
                cellule.Background = fond;

                // Les traits de la cellule restent gris : seul le soulignement
                // de fin de mois change de couleur. BorderBrush, lui, s'applique
                // a tous les cotes du Border et deborderait sur la droite.
                cellule.BorderBrush = Palette("Bordure");
                cellule.BorderThickness = new Thickness(0, 0, 1, 1);

                if (cellule.Tag is System.Windows.Shapes.Rectangle trait)
                {
                    trait.Fill = dernierDuMois ? Palette("Accent") : Brushes.Transparent;
                }
            }
        }
    }

    /// <summary>
    /// Demande au service le total du mois auquel appartient la semaine affichee.
    /// On se base sur la date du lundi : une semaine a cheval sur deux mois
    /// est donc rattachee au mois de son premier jour.
    /// </summary>
    /// <summary>Convertit la semaine recue du service en modele de calcul.</summary>
    private static SemaineTravail SemaineApiVersModele(SemaineApi semaine) => semaine.VersModele();

    private async Task ChargerTotalMoisAsync()
    {
        // Le mois civil en cours, et non celui de la semaine consultee :
        // c'est la reference dont on a besoin au quotidien.
        var aujourdhui = DateTime.Today;

        try
        {
            var total = await _api.TotalMoisAsync(aujourdhui.Year, aujourdhui.Month);

            TexteSupMois.Text = total.SupDix;
            TexteSupVingtCinqMois.Text = total.SupVingtCinq;
            TexteDimancheMois.Text = total.Dimanche;
            TexteManqueMois.Text = total.Manquantes;
            // La difference se lit avec les colonnes : ce sont les trois
            // tranches majorees qui la composent, pas le depassement de 35 h.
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
            // Le total mensuel est une information annexe : son echec ne doit
            // pas empecher la feuille de temps de s'afficher.
            TexteSupMois.Text = "—";
            TexteSupVingtCinqMois.Text = "—";
            TexteDimancheMois.Text = "—";
            TexteManqueMois.Text = "—";
        }

        await ChargerSoldeAsync();
    }

    /// <summary>
    /// Difference entre heures supplementaires et heures manquantes.
    /// Positive, il reste des heures a recuperer ; negative, il en manque.
    /// </summary>
    private void AfficherDifference(TextBlock cible, string supplementaires, string manquantes)
    {
        AfficherDifference(cible, EnDuree(supplementaires), EnDuree(manquantes));
    }

    private void AfficherDifference(TextBlock cible, TimeSpan supplementaires, TimeSpan manquantes)
    {
        var difference = supplementaires - manquantes;

        cible.Text = difference > TimeSpan.Zero
            ? "+" + Durees.Formater(difference)
            : Durees.Formater(difference);

        cible.Foreground = difference > TimeSpan.Zero
            ? (System.Windows.Media.Brush)FindResource("Accent")
            : difference < TimeSpan.Zero
                ? (System.Windows.Media.Brush)FindResource("Erreur")
                : (System.Windows.Media.Brush)FindResource("Texte");
    }

    /// <summary>Convertit une duree « hh:mm » du service, signe compris.</summary>
    private static TimeSpan EnDuree(string texte)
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

    /// <summary>
    /// Bilan des 52 dernieres semaines. Il ne depend pas de la semaine
    /// affichee : c'est un compteur glissant, propre au client.
    /// </summary>
    private async Task ChargerSoldeAsync()
    {
        try
        {
            var solde = await _api.SoldeAsync();

            TexteSupAn.Text = solde.SupDix;
            TexteSupVingtCinqAn.Text = solde.SupVingtCinq;
            TexteDimancheAn.Text = solde.Dimanche;
            TexteManqueAn.Text = solde.Manquantes;

            TexteConges.Text = $"Congés {solde.CongesPris}/{solde.CongesAcquis}";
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

    /// <summary>
    /// Affiche la periode couverte par la semaine. Remplace l'ancien
    /// « Chargement… », qui n'etait jamais efface et restait donc affiche
    /// en permanence, sans rien apprendre a l'utilisateur.
    /// </summary>
    private void AfficherPeriode()
    {
        var premier = _semaine.Jours.FirstOrDefault();
        var dernier = _semaine.Jours.LastOrDefault();

        if (premier is null || dernier is null
            || !DateOnly.TryParseExact(premier.Date, SemaineApi.FormatDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var debut)
            || !DateOnly.TryParseExact(dernier.Date, SemaineApi.FormatDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fin))
        {
            TexteStatut.Text = string.Empty;
            return;
        }

        TexteStatut.Text = $"du {debut:dd/MM} au {fin:dd/MM/yyyy}";
        TexteStatut.Foreground = Palette("TexteSecondaire");
    }

    /// <summary>Aligne les listes de navigation sur la semaine affichee, sans declencher de rechargement.</summary>
    private void SynchroniserNavigation()
    {
        var etait = _suspendu;
        _suspendu = true;

        try
        {
            if (!ChoixAnnee.Items.Contains(_semaine.AnneeIso))
            {
                ChoixAnnee.Items.Add(_semaine.AnneeIso);
            }

            ChoixAnnee.SelectedItem = _semaine.AnneeIso;

            if (ChoixSemaine.Items.Count != SemaineTravail.SemainesDansLAnnee(_semaine.AnneeIso))
            {
                RemplirSemaines(_semaine.AnneeIso, _semaine.Numero);
            }

            ChoixSemaine.SelectedItem = _semaine.Numero;
        }
        finally
        {
            _suspendu = etait;
        }
    }

    private void MettreAJourTotaux()
    {
        if (_semaine.AnneeIso <= 0 || _semaine.Numero <= 0)
        {
            return;
        }

        var modele = ConstruireModele();

        // Bilan de la semaine affichee : au-dela de 35 h, puis ce qui manque
        // par rapport au contrat de cette semaine.
        var contrat = TimeSpan.FromMinutes(modele.ContratHebdomadaireMinutes);

        var manque = modele.TotalTravaille < contrat ? contrat - modele.TotalTravaille : TimeSpan.Zero;

        // Les trois tranches majorees, telles qu'elles sont payees.
        var detail = modele.Detail;

        TexteSupSemaine.Text = Durees.Formater(detail.DureeDix);
        TexteSupVingtCinqSemaine.Text = Durees.Formater(detail.DureeVingtCinq);
        TexteDimancheSemaine.Text = Durees.Formater(detail.DureeDimanche);

        TexteManqueSemaine.Text = Durees.Formater(manque);

        // La difference compare ce qui est majore a ce qui manque.
        var majoreesSemaine = detail.DureeDix + detail.DureeVingtCinq + detail.DureeDimanche;

        AfficherDifference(TexteDiffSemaine, majoreesSemaine, manque);

        _totalTravaille.Text = Durees.Formater(modele.TotalTravaille);

        _heuresSemaine = modele.TotalTravaille;
        _majoreesSemaine = modele.HeuresMajorees;
        _solidariteSemaine = modele.TotalSolidarite;
        _ferieSemaine = modele.TotalFeriePaye;
        _congeSemaine = modele.TotalCongePaye;
        _maladieSemaine = modele.TotalMaladiePayee;
        AfficherSalairesPeriodes();

        for (var jour = 0; jour < 7; jour++)
        {
            var cellule = modele.Jours[jour];
            var chronologique = cellule.EstChronologique;

            // Un jour ferie chome est paye au volume prevu, mais ses heures ne
            // sont pas accomplies : elles s'affichent en rouge, comme une
            // absence, pour qu'on ne les confonde pas avec du travail reel.
            var ferie = jour < _semaine.Jours.Count && _semaine.Jours[jour].Ferie;
            var conge = jour < _semaine.Jours.Count && _semaine.Jours[jour].Conge;
            var maladie = jour < _semaine.Jours.Count && _semaine.Jours[jour].Maladie;

            // Champs vides : la duree affichee vient de la journee, non du modele,
            // pour que le ferie chome, le conge et l'arret portent bien leurs heures.
            var duree = cellule.DureeTravaillee
                ?? (ferie ? cellule.DureeFerie
                    : conge ? cellule.DureeConge
                    : maladie ? cellule.DureeMaladie : null);

            _travaille[jour].Text = chronologique || duree is not null
                ? Durees.Formater(duree)
                : "⚠";

            // Chacun garde la couleur de sa marque : bleu pour le conge, rouge
            // pour le ferie chome et l'arret, bleu d'accent pour le travail.
            _travaille[jour].Foreground = chronologique && !ferie && !maladie
                ? Palette("Accent")
                : conge ? new SolidColorBrush(CouleurConge)
                    : maladie ? new SolidColorBrush(CouleurMaladie)
                    : Palette("Erreur");

            _travaille[jour].ToolTip = !chronologique
                ? cellule.Valider().FirstOrDefault()
                : ferie ? "Jour férié chômé : payé au volume prévu, sans être travaillé" : null;
        }

        // Une journee incoherente ne produit aucun total : il faut le dire clairement,
        // sinon l'utilisateur croirait simplement que rien n'est saisi.
        var anomalies = modele.Valider();
        _coherent = anomalies.Count == 0;

        if (!_coherent)
        {
            TexteStatut.Text = anomalies[0];
            TexteStatut.Foreground = Palette("Erreur");
            _erreurAffichee = true;
        }
        else if (_erreurAffichee)
        {
            TexteStatut.Text = string.Empty;
            TexteStatut.Foreground = Palette("TexteSecondaire");
            _erreurAffichee = false;
        }
    }

    private SemaineTravail ConstruireModele()
    {
        var modele = SemaineTravail.Creer(_semaine.AnneeIso, _semaine.Numero);
        modele.ContratHebdomadaireMinutes = ContratMinutes;

        for (var jour = 0; jour < 7; jour++)
        {
            modele.Jours[jour].Arrivee = _arrivees[jour].Heure;
            modele.Jours[jour].PauseDebut = _pausesDebut[jour].Heure;
            modele.Jours[jour].PauseFin = _pausesFin[jour].Heure;
            modele.Jours[jour].Depart = _departs[jour].Heure;
            modele.Jours[jour].Maladie = _estMaladie[jour];
            modele.Jours[jour].Conge = _estConge[jour];
            modele.Jours[jour].Solidarite = _estSolidarite[jour];

            // La prise en charge vient du serveur : sans cette marque, le total
            // recalcule ici compterait des heures que le service exclut.
            modele.Jours[jour].MaladieNonPayee = jour < _semaine.Jours.Count
                && _semaine.Jours[jour].MaladieNonPayee;

            // Un ferie chome garde ses champs vides : seule la duree payee est
            // reprise, pour les totaux et l'affichage en rouge.
            modele.Jours[jour].FeriePaye = jour < _semaine.Jours.Count
                && _semaine.Jours[jour].Ferie;
            modele.Jours[jour].DureeFerie = jour < _semaine.Jours.Count
                && _semaine.Jours[jour].Ferie
                && modele.Jours[jour].DureeTravaillee is null
                    ? EnDuree(_semaine.Jours[jour].Travaille)
                    : TimeSpan.Zero;

            // Meme traitement pour un conge paye : champs vides, duree payee
            // retenue a part.
            modele.Jours[jour].DureeConge = jour < _semaine.Jours.Count
                && _semaine.Jours[jour].Conge
                && modele.Jours[jour].DureeTravaillee is null
                    ? EnDuree(_semaine.Jours[jour].Travaille)
                    : TimeSpan.Zero;

            // Et pour un arret maladie : le volume vient aussi du calendrier.
            modele.Jours[jour].DureeMaladie = jour < _semaine.Jours.Count
                && _semaine.Jours[jour].Maladie
                && modele.Jours[jour].DureeTravaillee is null
                    ? EnDuree(_semaine.Jours[jour].Travaille)
                    : TimeSpan.Zero;
        }

        return modele;
    }

    private void ValiderSelecteurs()
    {
        foreach (var selecteur in _arrivees) selecteur.Valider();
        foreach (var selecteur in _pausesDebut) selecteur.Valider();
        foreach (var selecteur in _pausesFin) selecteur.Valider();
        foreach (var selecteur in _departs) selecteur.Valider();
    }

    /// <summary>
    /// <summary>
    /// Cree une pastille cliquable. Grise au repos, coloree quand la journee
    /// porte la marque correspondante.
    /// </summary>
    private Ellipse CreerPastille(string libelle, Color couleur, int index, int type)
    {
        var pastille = new Ellipse
        {
            Width = 11,
            Height = 11,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center,

            // Creuse au repos : le contour porte la couleur, ce qui distingue
            // la pastille « maladie » de la pastille « conge » avant meme
            // qu'une journee soit marquee.
            Stroke = new SolidColorBrush(couleur),
            StrokeThickness = 1.4,
            Fill = Brushes.Transparent,
            ToolTip = libelle,
            Cursor = System.Windows.Input.Cursors.Hand
        };

        _couleursPastilles[type, index] = couleur;

        pastille.MouseLeftButtonDown += (_, _) =>
        {
            switch (type)
            {
                case 0:
                    BasculerMaladie(index);
                    break;

                case 1:
                    BasculerConge(index);
                    break;

                default:
                    BasculerSolidarite(index);
                    break;
            }
        };
        return pastille;
    }

    /// <summary>Colore chaque pastille selon l'etat de sa journee.</summary>
    private void RafraichirPastilles(int jour)
    {
        // Creuse quand la marque est absente, pleine quand elle est posee.
          AppliquerMarque(_pastillesMaladie[jour], _couleursPastilles[0, jour], _estMaladie[jour]);
          AppliquerMarque(_pastillesConge[jour], _couleursPastilles[1, jour], _estConge[jour]);
          AppliquerMarque(_pastillesSolidarite[jour], _couleursPastilles[2, jour], _estSolidarite[jour]);

        // Le contour des quatre horaires rappelle la marque du jour, que les
        // champs soient remplis ou non.
        var marque = _estMaladie[jour]
            ? _couleursPastilles[0, jour]
            : _estConge[jour]
                ? _couleursPastilles[1, jour]
                : _estSolidarite[jour] ? _couleursPastilles[2, jour] : Colors.Transparent;

        var pinceau = new SolidColorBrush(marque);

        _arrivees[jour].Contour = pinceau;
        _pausesDebut[jour].Contour = pinceau;
        _pausesFin[jour].Contour = pinceau;
        _departs[jour].Contour = pinceau;
    }

    private static void AppliquerMarque(Ellipse pastille, Color couleur, bool actif)
    {
        var pinceau = new SolidColorBrush(couleur);

        pastille.Fill = actif ? pinceau : Brushes.Transparent;
        pastille.Stroke = pinceau;
    }

    /// <summary>
    /// Bascule l'arret maladie d'une journee : pose la marque, ou la retire
    /// si elle y etait deja. Un conge et un arret ne vont pas ensemble.
    /// </summary>
    private void BasculerMaladie(int jour)
    {
        if (_suspendu)
        {
            return;
        }

        _estMaladie[jour] = !_estMaladie[jour];

        if (_estMaladie[jour])
        {
            _estConge[jour] = false;
            _estSolidarite[jour] = false;
        }

        RafraichirPastilles(jour);
        ViderHoraires(jour);
        AppliquerCouleurJour(jour);
        MarquerModifie(true);
    }

    /// <summary>Meme traitement pour un conge paye : jour paye, non travaille.</summary>
    private void BasculerConge(int jour)
    {
        if (_suspendu)
        {
            return;
        }

        _estConge[jour] = !_estConge[jour];

        if (_estConge[jour])
        {
            _estMaladie[jour] = false;
            _estSolidarite[jour] = false;
        }

        RafraichirPastilles(jour);
        ViderHoraires(jour);
        AppliquerCouleurJour(jour);
        MarquerModifie(true);
    }

    /// <summary>
    /// Bascule la journee de solidarite.
    ///
    /// Contrairement a un arret ou a un conge, la journee est travaillee : les
    /// horaires sont conserves. Seule la paie change, ces heures n'etant pas
    /// remunerees.
    /// </summary>
    private void BasculerSolidarite(int jour)
    {
        if (_suspendu)
        {
            return;
        }

        _estSolidarite[jour] = !_estSolidarite[jour];

        if (_estSolidarite[jour])
        {
            _estMaladie[jour] = false;
            _estConge[jour] = false;
        }

        RafraichirPastilles(jour);
        MettreAJourTotaux();
        AppliquerCouleurJour(jour);
        MarquerModifie(true);
    }

    private void ViderHoraires(int jour)
    {
        if (!_estMaladie[jour] && !_estConge[jour])
        {
            return;
        }

        _arrivees[jour].Heure = null;
        _pausesDebut[jour].Heure = null;
        _pausesFin[jour].Heure = null;
        _departs[jour].Heure = null;
    }

    private void AppliquerCouleurJour(int jour)
    {
        _etiquettesJours[jour].Foreground = _estMaladie[jour]
            ? Palette("Erreur")
            : _estConge[jour] ? Palette("Accent") : Palette("Texte");
    }

    private void MarquerModifie(bool modifie)    {
        _modifie = modifie;
        MettreAJourEtatModifie();
    }

    /// <summary>
    /// Le bouton Enregistrer couvre deux choses : la feuille de temps et les
    /// salaires. Il s'active des que l'une ou l'autre a change, pour que
    /// l'utilisateur garde la main sur ce qui part sur le serveur.
    /// </summary>
    private void MettreAJourEtatModifie()
    {
        var enAttente = _modifie || _salairesModifies;

        BoutonEnregistrer.IsEnabled = enAttente && _coherent && !_suspendu;
        Title = enAttente
            ? $"MelTime — {Profil.Identifiant} *"
            : $"MelTime — {Profil.Identifiant}";
    }

    // ------------------------------------------------------------------
    // Evenements
    // ------------------------------------------------------------------

    private void SurHeureModifiee(object? sender, EventArgs e)
    {
        if (_suspendu)
        {
            return;
        }

        MettreAJourTotaux();
        MarquerModifie(true);
    }

    private void Contrat_Modifie(object sender, SelectionChangedEventArgs e)
    {
        if (_suspendu)
        {
            return;
        }

        MettreAJourTotaux();
        MarquerModifie(true);

        // Le contrat vaut aussi pour les semaines a venir : on le reporte sur
        // la fiche client, sans quoi il faudrait le ressaisir chaque mois.
        _ = EnregistrerContratAuProfilAsync();
    }

    /// <summary>
    /// Reporte le contrat sur la fiche client. Les semaines deja enregistrees
    /// gardent le leur : seul l'avenir est concerne.
    /// </summary>
    private async Task EnregistrerContratAuProfilAsync()
    {
        try
        {
            var debut = Profil.DebutContrat?.ToString(SemaineApi.FormatDate, CultureInfo.InvariantCulture);

            await _api.EnregistrerProfilAsync(debut, ContratMinutes);

            _contratFiche = ContratMinutes;

            CalculerPrixHeure();
            AfficherSalairesPeriodes();
        }
        catch (Exception ex)
        {
            AfficherBandeau("Contrat non reporté sur la fiche : " + ex.Message);
        }
    }

    private void EffacerJour(int jour)
    {
        _suspendu = true;

        try
        {
            _arrivees[jour].Heure = null;
            _pausesDebut[jour].Heure = null;
            _pausesFin[jour].Heure = null;
            _departs[jour].Heure = null;
        }
        finally
        {
            _suspendu = false;
        }

        MettreAJourTotaux();
        MarquerModifie(true);
    }

    private void ChoixAnnee_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suspendu || ChoixAnnee.SelectedItem is not int annee)
        {
            return;
        }

        var numero = ChoixSemaine.SelectedItem is int courant ? courant : 1;

        _suspendu = true;
        RemplirSemaines(annee, numero);
        _suspendu = false;

        _ = ChargerSemaineAsync(annee, numero);
    }

    private void ChoixSemaine_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suspendu || ChoixAnnee.SelectedItem is not int annee || ChoixSemaine.SelectedItem is not int numero)
        {
            return;
        }

        _ = ChargerSemaineAsync(annee, numero);
    }

    private async void BoutonPrecedent_Click(object sender, RoutedEventArgs e) => await NaviguerAsync(-1);

    private async void BoutonSuivant_Click(object sender, RoutedEventArgs e) => await NaviguerAsync(1);

    private async Task NaviguerAsync(int decalage)
    {
        var lundi = SemaineTravail.LundiDeLaSemaine(_semaine.AnneeIso, _semaine.Numero).AddDays(7 * decalage);
        var (anneeIso, numero) = SemaineTravail.SemaineIsoDe(lundi);

        await ChargerSemaineAsync(anneeIso, numero);
    }

    private async void BoutonAujourdhui_Click(object sender, RoutedEventArgs e)
    {
        var (anneeIso, numero) = SemaineTravail.SemaineIsoDe(DateOnly.FromDateTime(DateTime.Today));
        await ChargerSemaineAsync(anneeIso, numero);
    }

    /// <summary>
    /// Exporte la semaine affichee en PDF, en paysage, puis l'ouvre dans le
    /// lecteur par defaut. L'enregistrement se fait ensuite depuis ce
    /// lecteur, ou depuis le navigateur qui l'affiche.
    ///
    /// Le document est construit a partir du modele en cours, et non des
    /// donnees enregistrees : ce qui est imprime correspond a ce qui est a
    /// l'ecran, y compris une saisie non encore enregistree.
    /// </summary>
    private void BoutonImprimer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var modele = ConstruireModele();
            var semaine = SemaineApi.Depuis(modele, Profil.Pays);

            var nom = $"{Profil.Prenom} {Profil.Nom}".Trim();
            var version = VersionApplication.Lire(typeof(FenetrePrincipale).Assembly);

            var octets = FeuilleSemainePdf.Generer(semaine, nom, version);

            var chemin = EcrireFeuille(octets, semaine);

            Process.Start(new ProcessStartInfo(chemin) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Dialogue.Informer(this, "Export impossible", ex.Message);
        }
    }

    /// <summary>
    /// Ecrit le PDF dans le dossier temporaire et retourne son chemin.
    ///
    /// Si le fichier est deja ouvert dans un lecteur qui le verrouille,
    /// l'ecriture echoue : on produit alors une copie horodatee, plutot que
    /// d'obliger l'utilisateur a fermer sa fenetre.
    /// </summary>
    private static string EcrireFeuille(byte[] octets, SemaineApi semaine)
    {
        var dossier = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MelTime");
        Directory.CreateDirectory(dossier);

        var nom = $"MelTime-S{semaine.Numero:00}-{semaine.AnneeIso}";
        var chemin = System.IO.Path.Combine(dossier, nom + ".pdf");

        try
        {
            File.WriteAllBytes(chemin, octets);
            return chemin;
        }
        catch (IOException)
        {
            var copie = System.IO.Path.Combine(dossier, $"{nom}-{DateTime.Now:HHmmss}.pdf");
            File.WriteAllBytes(copie, octets);
            return copie;
        }
    }

    private async void BoutonHorairesDefaut_Click(object sender, RoutedEventArgs e)
    {
        // Les horaires sont propres au client connecte : le modele enregistre
        // ici prereplira ses propres semaines vides, et personne d'autre.
        var fenetre = new FenetreHorairesDefaut(_api)
        {
            Owner = this
        };

        if (fenetre.ShowDialog() != true)
        {
            return;
        }

        // Le modele vient de changer : on recharge pour que la semaine affichee
        // en profite immediatement, sans avoir a cliquer sur « Recharger ».
        // Mais jamais au prix d'une saisie en cours : on demande alors.
        if (_modifie)
        {
            var confirmation = MessageBox.Show(this,
                "Vos horaires par défaut ont été enregistrés." + Environment.NewLine + Environment.NewLine
                + "Recharger la semaine pour les appliquer ?" + Environment.NewLine
                + "Vos modifications non enregistrées seront perdues.",
                "MelTime", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);

            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }
        }

        await ChargerSemaineAsync(_semaine.AnneeIso, _semaine.Numero);
    }

    private async void BoutonActualiser_Click(object sender, RoutedEventArgs e)
    {
        if (_modifie)
        {
            var confirmation = MessageBox.Show(this,
                "Des modifications ne sont pas enregistrées et seront perdues." + Environment.NewLine
                + "Recharger malgré tout ?",
                "MelTime", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);

            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }
        }

        await ChargerSemaineAsync(_semaine.AnneeIso, _semaine.Numero);
    }

    private async void BoutonEnregistrer_Click(object sender, RoutedEventArgs e)
    {
        ValiderSelecteurs();
        MettreAJourTotaux();

        if (!_coherent)
        {
            MessageBox.Show(this,
                "La feuille de temps contient une incohérence :" + Environment.NewLine
                + Environment.NewLine + TexteStatut.Text,
                "Enregistrement impossible", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            BoutonEnregistrer.IsEnabled = false;
            TexteStatut.Text = "Enregistrement…";

            var semaineEnregistree = _modifie;

            // La feuille de temps n'est envoyee que si elle a change :
            // enregistrer les seuls salaires ne doit pas reecrire la semaine.
            if (_modifie)
            {
                var modele = ConstruireModele();
                _semaine = await _api.EnregistrerSemaineAsync(SemaineApi.Depuis(modele));

                AfficherSemaine();
                await ChargerTotalMoisAsync();
            }

            if (_salairesModifies)
            {
                await EnregistrerSalairesAsync();
            }

            MarquerModifie(false);

            // La confirmation s'affiche en haut, dans la barre d'etat :
            // inutile d'en ajouter une seconde a cote du panneau.
            TexteStatut.Text = semaineEnregistree
                ? $"Enregistré — semaine {_semaine.Numero}."
                : "Salaires enregistrés.";

            // Les salaires sont peut-etre ceux qui manquaient a l'accueil :
            // c'est le moment de proposer les calendriers.
            await ProposerCalendriersSiBesoinAsync();
        }
        catch (UnauthorizedAccessException)
        {
            SignalerSessionExpiree();
        }
        catch (Exception ex)
        {
            MarquerModifie(true);
            TexteStatut.Text = "Enregistrement impossible";
            AfficherBandeau("L'enregistrement a échoué : " + ex.Message);
        }
    }

    // ------------------------------------------------------------------
    // Salaire et prix de l'heure
    // ------------------------------------------------------------------

    /// <summary>Remplit la liste des modes de carence, une seule fois.</summary>
    private void RemplirChoixCarence()
    {
        if (ChoixCarence.Items.Count > 0)
        {
            return;
        }

        ChoixCarence.Items.Add("Jamais");
        ChoixCarence.Items.Add("À chaque arrêt");
        ChoixCarence.Items.Add("Une fois par an");
    }

    /// <summary>
    /// Enregistre le mode de carence des qu'il change : il conditionne le
    /// calcul des arrets maladie cote service.
    /// </summary>
    private async void Carence_Modifiee(object sender, SelectionChangedEventArgs e)
    {
        if (_chargementReglages)
        {
            return;
        }

        _reglages.Carence = ChoixCarence.SelectedIndex switch
        {
            0 => CarenceMaladie.Jamais,
            2 => CarenceMaladie.UneFoisParAn,
            _ => CarenceMaladie.Toujours
        };

        try
        {
            _reglages = await _api.EnregistrerReglagesAsync(_reglages);

            // On relit ce que le serveur a retenu : s'il renvoie autre chose
            // que le choix affiche, c'est l'enregistrement qui est en cause.
            var relu = await _api.ReglagesAsync();

            if (relu.Carence != _reglages.Carence)
            {
                AfficherBandeau($"Le serveur a retenu « {relu.Carence} » au lieu de « {_reglages.Carence} ».");
            }

            _reglages = relu;
            TexteStatut.Text = $"Carence enregistrée : {relu.Carence}.";

            await ChargerSemaineAsync(_semaine.AnneeIso, _semaine.Numero);
            await ChargerTotalMoisAsync();
            await ChargerSoldeAsync();
        }
        catch (Exception ex)
        {
            AfficherBandeau("Carence non enregistrée : " + ex.Message);
        }
    }

    private async Task ChargerReglagesAsync()
    {
        try
        {
            _chargementReglages = true;

            _reglages = await _api.ReglagesAsync();

            ChampSalaireBrut.Text = FormaterMontant(_reglages.SalaireBrut);
            ChampSalaireNet.Text = FormaterMontant(_reglages.SalaireNet);

            RemplirChoixCarence();
            ChoixCarence.SelectedIndex = (int)_reglages.Carence switch
            {
                0 => 0,
                2 => 2,
                _ => 1
            };
        }
        catch (Exception)
        {
            // Les salaires sont une commodite : leur absence n'empeche rien.
        }
        finally
        {
            _chargementReglages = false;
            CalculerPrixHeure();
        }
    }

    /// <summary>Envoie les salaires saisis au service.</summary>
    private async Task EnregistrerSalairesAsync()
    {
        // La carence fait partie des memes reglages : la conserver, sinon
        // l'enregistrement des salaires la remettrait a sa valeur par defaut.
        _reglages.SalaireBrut = LireMontant(ChampSalaireBrut.Text);
        _reglages.SalaireNet = LireMontant(ChampSalaireNet.Text);

        await _api.EnregistrerReglagesAsync(_reglages);

        _salairesModifies = false;
    }

    /// <summary>
    /// Toute frappe dans un salaire rend le bouton Enregistrer actif.
    /// Rien ne part sur le serveur sans que l'utilisateur l'ait decide.
    /// </summary>
    private void ChampSalaire_TextChanged(object sender, TextChangedEventArgs e)
    {
        CalculerPrixHeure();

        if (_chargementReglages || _suspendu)
        {
            return;
        }

        if (!_salairesModifies)
        {
            _salairesModifies = true;
            MettreAJourEtatModifie();
        }
    }

    /// <summary>
    /// Prix de l'heure = salaire mensuel divise par les heures mensualisees
    /// legales, soit 151,67 h (35 x 52 / 12). Le contrat du client est
    /// informatif : il n entre pas dans ce calcul. Ce prix reste stable
    /// d un mois a l autre, comme sur un bulletin de paie.
    /// </summary>
    private void CalculerPrixHeure()
    {
        // Reference legale de 151,67 h, independante du contrat du client.
        var heuresMensuelles = Mensualisation.Heures;
        var brut = LireMontant(ChampSalaireBrut.Text);
        var net = LireMontant(ChampSalaireNet.Text);

        if (heuresMensuelles <= 0)
        {
            TextePrixBrut.Text = "—";
            TextePrixNet.Text = "—";
            TexteCharges.Text = "—";
            return;
        }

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

        AfficherSalairesPeriodes();
    }

    /// <summary>
    /// Precalcul des salaires : pour chaque periode, les heures accomplies
    /// multipliees par le taux horaire. Le taux se deduit du salaire mensuel
    /// et des heures mensualisees du contrat.
    /// </summary>
    private void AfficherSalairesPeriodes()
    {
        // Reference legale de 151,67 h, independante du contrat du client.
        var heuresMensuelles = Mensualisation.Heures;

        var brut = heuresMensuelles > 0 ? LireMontant(ChampSalaireBrut.Text) : null;
        var net = heuresMensuelles > 0 ? LireMontant(ChampSalaireNet.Text) : null;

        var tauxBrut = brut is > 0 ? (decimal?)((double)brut.Value / heuresMensuelles) : null;
        var tauxNet = net is > 0 ? (decimal?)((double)net.Value / heuresMensuelles) : null;

        AfficherTravaille(TexteTravailleSemaine, _heuresSemaine, _solidariteSemaine, _ferieSemaine, _congeSemaine, _maladieSemaine);
        TexteBrutSemaine.Text = Montant(tauxBrut, _majoreesSemaine);
        TexteNetSemaine.Text = Montant(tauxNet, _majoreesSemaine);

        AfficherTravaille(TexteTravailleMois, _heuresMois, _solidariteMois, _ferieMois, _congeMois, _maladieMois);
        TexteBrutMois.Text = Montant(tauxBrut, _majoreesMois);
        TexteNetMois.Text = Montant(tauxNet, _majoreesMois);

        AfficherTravaille(TexteTravailleAn, _heuresAnnee, _solidariteAnnee, _ferieAnnee, _congeAnnee, _maladieAnnee);
        TexteBrutAn.Text = Montant(tauxBrut, _majoreesAnnee);
        TexteNetAn.Text = Montant(tauxNet, _majoreesAnnee);

        // Salaire moyen mensuel : le montant annuel reparti sur douze mois.
        // Salaire contractuel : les montants saisis dans les tarifs, sans
        // recalcul. Une moyenne sur l'annee n'aurait de sens que si elle
        // etait complete, ce qui n'est pas le cas en debut d'activite.
        RunSalaireBrut.Text = brut is null
            ? "— brut  ·  "
            : $"{brut.Value:N2} € brut  ·  ";

        RunSalaireNet.Text = net is null
            ? "— net"
            : $"{net.Value:N2} € net";
    }


    /// <summary>
    /// Heures travaillees, suivies des deux corrections qui menent au salaire.
    ///
    /// La solidarite se retire (travaillee, non payee), le ferie chome
    /// s'ajoute (paye, non travaille). Chacun garde sa couleur, la meme que
    /// dans la colonne DIF. Le signe evite toute ambiguite de lecture.
    /// </summary>
    private static void AfficherTravaille(
        TextBlock cible,
        TimeSpan travaille,
        TimeSpan solidarite,
        TimeSpan ferie,
        TimeSpan conge,
        TimeSpan maladie)
    {
        cible.Inlines.Clear();
        cible.Inlines.Add(new Run(Durees.Formater(travaille)));

        if (ferie > TimeSpan.Zero)
        {
            cible.Inlines.Add(new Run($" + ({Durees.Formater(ferie)}) férié")
            {
                Foreground = new SolidColorBrush(CouleurFerie)
            });
        }

        if (conge > TimeSpan.Zero)
        {
            cible.Inlines.Add(new Run($" + ({Durees.Formater(conge)}) congé")
            {
                Foreground = new SolidColorBrush(CouleurConge)
            });
        }

        if (maladie > TimeSpan.Zero)
        {
            cible.Inlines.Add(new Run($" + ({Durees.Formater(maladie)}) maladie")
            {
                Foreground = new SolidColorBrush(CouleurMaladie)
            });
        }

        if (solidarite > TimeSpan.Zero)
        {
            cible.Inlines.Add(new Run($" − ({Durees.Formater(solidarite)}) solidarité")
            {
                Foreground = new SolidColorBrush(CouleurSolidarite)
            });
        }
    }

    private static string Montant(decimal? taux, TimeSpan heures) =>
        taux is null || heures <= TimeSpan.Zero
            ? "—"
            : $"{(decimal)heures.TotalHours * taux.Value:N2} €";

    /// <summary>
    /// Montant calcule sur un equivalent en heures majorees, deja exprime en
    /// heures decimales (1,25 pour une heure majoree de 25 %).
    /// </summary>
    private static string Montant(decimal? taux, double heures) =>
        taux is null || heures <= 0
            ? "—"
            : $"{(decimal)heures * taux.Value:N2} €";

    /// <summary>Lit un nombre decimal transmis par le serveur, 0 si illisible.</summary>
    private static double EnNombre(string? texte) =>
        double.TryParse(texte, NumberStyles.Any, CultureInfo.InvariantCulture, out var valeur)
            ? valeur
            : 0;

    private static decimal? LireMontant(string texte)
    {
        var propre = texte.Replace(" ", string.Empty).Replace(",", ".");

        return decimal.TryParse(propre, NumberStyles.Any, CultureInfo.InvariantCulture, out var valeur)
            ? valeur
            : null;
    }

    private static string FormaterMontant(decimal? montant) =>
        montant is null ? string.Empty : montant.Value.ToString("0.00", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------
    // Bandeau d'erreur intégré
    // ------------------------------------------------------------------

    private void AfficherBandeau(string message)
    {
        TexteBandeau.Text = message;
        BandeauErreur.Visibility = Visibility.Visible;
    }

    private void BoutonFermerBandeau_Click(object sender, RoutedEventArgs e) =>
        BandeauErreur.Visibility = Visibility.Collapsed;

    // ------------------------------------------------------------------
    // Deplacement et boutons de fenetre
    // ------------------------------------------------------------------

    /// <summary>
    /// L'en-tete fait office de barre de titre : glisser deplace la fenetre,
    /// double-cliquer bascule entre taille normale et plein ecran.
    /// Les controles qu'il contient absorbent leurs propres clics, la saisie
    /// n'est donc jamais perturbee.
    /// </summary>
    private void EnTete_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;

            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void BoutonReduire_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void BoutonFermer_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void BoutonDeconnexion_Click(object sender, RoutedEventArgs e)
    {
        await _api.DeconnecterAsync();
        _session.EffacerJeton();

        // On ne quitte plus l'application : on revient a l'ecran de connexion,
        // ou l'utilisateur peut changer de compte ou d'adresse de serveur.
        _retourALaConnexion = true;
        Close();

        if (Application.Current is App application)
        {
            await application.DemarrerCycleAsync();
        }
    }

    private void SignalerSessionExpiree()
    {
        MessageBox.Show(this,
            "Votre session a expiré." + Environment.NewLine
            + "Le client va se fermer : relancez-le pour vous reconnecter.",
            "MelTime", MessageBoxButton.OK, MessageBoxImage.Warning);

        _session.EffacerJeton();
        Close();
    }

    private static TimeOnly? EnHeure(string? texte) =>
        string.IsNullOrWhiteSpace(texte)
            ? null
            : TimeOnly.TryParseExact(texte, SemaineApi.FormatHeure, CultureInfo.InvariantCulture, DateTimeStyles.None, out var heure)
                ? heure
                : null;
}
