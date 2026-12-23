using System.Globalization;
using MelTime.Core.Agenda;
using MelTime.Core.Api;
using MelTime.Core.Modeles;
using Microsoft.Data.Sqlite;

namespace MelTime.Service.Donnees;

/// <summary>
/// Base de donnees propre a un client : ses feuilles de temps.
/// Un fichier par client, isole des autres : la sauvegarde et la suppression
/// d'un client se ramenent a une operation sur un seul fichier.
/// Seuls les horaires saisis sont stockes : les totaux sont toujours recalcules.
/// </summary>
public sealed class BaseClient
{
    private const string FormatHeure = "HH:mm";

    /// <summary>
    /// Seuil legal hebdomadaire en France : au-dela de 35 h, les heures
    /// accomplies sont des heures supplementaires, quel que soit le contrat.
    /// Un contrat de 36 h 45 en produit donc 1 h 45 chaque semaine.
    /// </summary>
    private static readonly TimeSpan SeuilLegal = TimeSpan.FromHours(35);

    private readonly string _chaineConnexion;

    public BaseClient(string cheminFichier)
    {
        if (string.IsNullOrWhiteSpace(cheminFichier))
        {
            throw new ArgumentException("Le chemin de la base est obligatoire.", nameof(cheminFichier));
        }

        CheminFichier = cheminFichier;

        var dossier = Path.GetDirectoryName(cheminFichier);
        if (!string.IsNullOrEmpty(dossier))
        {
            Directory.CreateDirectory(dossier);
        }

        _chaineConnexion = new SqliteConnectionStringBuilder
        {
            DataSource = cheminFichier,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();
    }

    public string CheminFichier { get; }

    /// <summary>Cree les tables si necessaire.</summary>
    public void Initialiser()
    {
        using var connexion = Ouvrir();
        using var commande = connexion.CreateCommand();
        commande.CommandText = """
            CREATE TABLE IF NOT EXISTS semaines (
                annee_iso       INTEGER NOT NULL,
                numero          INTEGER NOT NULL,
                contrat_minutes INTEGER NOT NULL DEFAULT 2100,
                PRIMARY KEY (annee_iso, numero)
            );

            CREATE TABLE IF NOT EXISTS journees (
                annee_iso   INTEGER NOT NULL,
                numero      INTEGER NOT NULL,
                jour        INTEGER NOT NULL,
                arrivee     TEXT    NULL,
                pause_debut TEXT    NULL,
                pause_fin   TEXT    NULL,
                depart      TEXT    NULL,
                maladie     INTEGER NOT NULL DEFAULT 0,
                conge       INTEGER NOT NULL DEFAULT 0,
                solidarite  INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (annee_iso, numero, jour),
                FOREIGN KEY (annee_iso, numero) REFERENCES semaines (annee_iso, numero) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS horaires_defaut (
                modele      INTEGER NOT NULL DEFAULT 0,
                jour        INTEGER NOT NULL,
                arrivee     TEXT    NULL,
                pause_debut TEXT    NULL,
                pause_fin   TEXT    NULL,
                depart      TEXT    NULL,
                PRIMARY KEY (modele, jour)
            );

            CREATE TABLE IF NOT EXISTS reglages (
                cle    TEXT PRIMARY KEY,
                valeur TEXT NULL
            );
            """;
        commande.ExecuteNonQuery();

        MigrerSchema(connexion);
    }

    /// <summary>
    /// Ajoute les colonnes apparues apres la premiere version.
    /// Chaque client possede sa propre base : sans cette etape, une base deja
    /// creee resterait sans les nouvelles colonnes, et les requetes echoueraient.
    /// </summary>
    private static void MigrerSchema(SqliteConnection connexion)
    {
        using var inventaire = connexion.CreateCommand();
        inventaire.CommandText = "PRAGMA table_info(journees);";

        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var lecteur = inventaire.ExecuteReader())
        {
            while (lecteur.Read())
            {
                colonnes.Add(lecteur.GetString(1));
            }
        }

        if (!colonnes.Contains("maladie"))
        {
            using var migration = connexion.CreateCommand();
            migration.CommandText = "ALTER TABLE journees ADD COLUMN maladie INTEGER NOT NULL DEFAULT 0;";
            migration.ExecuteNonQuery();
        }

        if (!colonnes.Contains("conge"))
        {
            using var migration = connexion.CreateCommand();
            migration.CommandText = "ALTER TABLE journees ADD COLUMN conge INTEGER NOT NULL DEFAULT 0;";
            migration.ExecuteNonQuery();
        }

        if (!colonnes.Contains("solidarite"))
        {
            using var migration = connexion.CreateCommand();
            migration.CommandText = "ALTER TABLE journees ADD COLUMN solidarite INTEGER NOT NULL DEFAULT 0;";
            migration.ExecuteNonQuery();
        }

        // Les horaires types passent d'un modele unique a cinq modeles en
        // rotation : la cle devient (modele, jour). SQLite ne sait pas changer
        // une cle primaire, la table doit etre reconstruite.
        var colonnesTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var inventaireTypes = connexion.CreateCommand())
        {
            inventaireTypes.CommandText = "PRAGMA table_info(horaires_defaut);";

            using var lecteur = inventaireTypes.ExecuteReader();
            while (lecteur.Read())
            {
                colonnesTypes.Add(lecteur.GetString(1));
            }
        }

        if (!colonnesTypes.Contains("modele"))
        {
            using var migration = connexion.CreateCommand();
            migration.CommandText = """
                CREATE TABLE horaires_defaut_cycle (
                    modele      INTEGER NOT NULL DEFAULT 0,
                    jour        INTEGER NOT NULL,
                    arrivee     TEXT    NULL,
                    pause_debut TEXT    NULL,
                    pause_fin   TEXT    NULL,
                    depart      TEXT    NULL,
                    PRIMARY KEY (modele, jour)
                );

                INSERT INTO horaires_defaut_cycle (modele, jour, arrivee, pause_debut, pause_fin, depart)
                SELECT 0, jour, arrivee, pause_debut, pause_fin, depart FROM horaires_defaut;

                DROP TABLE horaires_defaut;

                ALTER TABLE horaires_defaut_cycle RENAME TO horaires_defaut;
                """;
            migration.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Indices des journees d'arret dont les heures ne sont pas prises en
    /// charge : aucune si la prise en charge est totale, toutes si elle est
    /// nulle, et toutes celles des arrets suivant le premier de l'annee si
    /// elle est annuelle.
    /// </summary>
    private HashSet<int> JoursNonPrisEnCharge(SemaineTravail semaine)
    {
        var resultat = new HashSet<int>();

        var carence = LireCarence();

        // Prise en charge totale : toutes les heures comptent.
        if (carence == CarenceMaladie.Toujours)
        {
            return resultat;
        }

        // Regroupement en series de jours consecutifs : la decision se prend
        // pour l'arret entier, et non jour par jour.
        var serie = new List<int>();

        for (var index = 0; index <= semaine.Jours.Count; index++)
        {
            var maladie = index < semaine.Jours.Count && semaine.Jours[index].Maladie;

            if (maladie)
            {
                serie.Add(index);
                continue;
            }

            if (serie.Count == 0)
            {
                continue;
            }

            // Jamais : aucun arret n'est pris en charge.
            // Une fois par an : seul le premier arret de l'annee l'est.
            var prisEnCharge = carence == CarenceMaladie.UneFoisParAn
                && EstPremierArretDeLAnnee(semaine, serie[0]);

            if (!prisEnCharge)
            {
                foreach (var jour in serie)
                {
                    resultat.Add(jour);
                }
            }

            serie = new List<int>();
        }

        return resultat;
    }

    /// <summary>Mode de carence enregistre pour ce client.</summary>
    private CarenceMaladie LireCarence()
    {
        var texte = LireReglage("carence");

        return int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var valeur)
               && Enum.IsDefined(typeof(CarenceMaladie), valeur)
            ? (CarenceMaladie)valeur
            : CarenceMaladie.Toujours;
    }

    /// <summary>
    /// Vrai si aucun arret maladie n'a precede ce jour dans l'annee civile :
    /// la carence annuelle s'applique alors.
    /// </summary>
    private bool EstPremierArretDeLAnnee(SemaineTravail semaine, int indexJour)
    {
        var date = semaine.Jours[indexJour].Date;
        var premierJanvier = new DateOnly(date.Year, 1, 1);

        var (anneeDepart, numeroDepart) = SemaineTravail.SemaineIsoDe(premierJanvier);
        var lundi = SemaineTravail.LundiDeLaSemaine(anneeDepart, numeroDepart);

        for (; lundi < date; lundi = lundi.AddDays(7))
        {
            var (annee, numero) = SemaineTravail.SemaineIsoDe(lundi);
            // Chargement brut : reappliquer la prise en charge ici relancerait
            // ce meme parcours, jusqu'a saturer la pile.
            var precedente = Charger(annee, numero, appliquerPriseEnCharge: false);

            if (precedente is not null && precedente.Jours.Any(j => j.Maladie && j.Date < date))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Charge une semaine. Retourne null si elle n'a jamais ete saisie.
    /// </summary>
    public SemaineTravail? Charger(int anneeIso, int numero)
        => Charger(anneeIso, numero, appliquerPriseEnCharge: true);

    /// <summary>
    /// Charge une semaine. Le parametre interne evite la recursion : la prise
    /// en charge annuelle doit consulter les semaines precedentes, sans quoi
    /// elle se rappellerait elle-meme indefiniment.
    /// </summary>
    private SemaineTravail? Charger(int anneeIso, int numero, bool appliquerPriseEnCharge)
    {
        using var connexion = Ouvrir();

        int contrat;

        using (var commande = connexion.CreateCommand())
        {
            commande.CommandText = """
                SELECT contrat_minutes FROM semaines
                WHERE annee_iso = $annee AND numero = $numero;
                """;
            commande.Parameters.AddWithValue("$annee", anneeIso);
            commande.Parameters.AddWithValue("$numero", numero);

            var valeur = commande.ExecuteScalar();

            if (valeur is null or DBNull)
            {
                return null;
            }

            contrat = Convert.ToInt32(valeur, CultureInfo.InvariantCulture);
        }

        var semaine = SemaineTravail.Creer(anneeIso, numero);
        semaine.ContratHebdomadaireMinutes = contrat;

        using (var commande = connexion.CreateCommand())
        {
            commande.CommandText = """
                SELECT jour, arrivee, pause_debut, pause_fin, depart, maladie, conge, solidarite FROM journees
                WHERE annee_iso = $annee AND numero = $numero;
                """;
            commande.Parameters.AddWithValue("$annee", anneeIso);
            commande.Parameters.AddWithValue("$numero", numero);

            using var lecteur = commande.ExecuteReader();

            while (lecteur.Read())
            {
                var index = lecteur.GetInt32(0);

                if (index < 0 || index >= semaine.Jours.Count)
                {
                    continue;
                }

                var jour = semaine.Jours[index];
                jour.Arrivee = LireHeure(lecteur, 1);
                jour.PauseDebut = LireHeure(lecteur, 2);
                jour.PauseFin = LireHeure(lecteur, 3);
                jour.Depart = LireHeure(lecteur, 4);
                jour.Maladie = lecteur.GetInt32(5) != 0;
                jour.Conge = lecteur.GetInt32(6) != 0;
                jour.Solidarite = lecteur.GetInt32(7) != 0;
            }
        }

        // Une journee d'arret est payee au volume prevu : on lui donne les
        // horaires du modele, faute de quoi elle apparaitrait comme un manque.
        // Un conge suit la meme regle, mais sans recopier ses horaires : la
        // journee n'est pas travaillee, et ses heures n'entrent ni dans le
        // total ni dans les majorations.
        if (appliquerPriseEnCharge && semaine.Jours.Any(j => j.Maladie || j.Conge))
        {
            var modele = ChargerHorairesTypes().ModelePour(anneeIso, numero);

            // Les journees non prises en charge sont marquees pour etre exclues
            // du total, qu'elles aient des horaires ou non : la saisie manuelle
            // compte autant que le modele.
            var nonPayees = JoursNonPrisEnCharge(semaine);

            for (var index = 0; index < semaine.Jours.Count; index++)
            {
                var jour = semaine.Jours[index];

                if (jour.Maladie)
                {
                    jour.MaladieNonPayee = nonPayees.Contains(index);

                    // Meme regle que le conge : le volume vient du calendrier,
                    // les horaires ne sont pas recopies. La journee n'est pas
                    // travaillee ; elle est payee selon la carence.
                    if (modele is not null && index < modele.Length && !modele[index].EstVide)
                    {
                        jour.DureeMaladie = DureeDuModele(modele[index]);
                    }

                    continue;
                }

                if (jour.Conge && modele is not null && index < modele.Length && !modele[index].EstVide)
                {
                    // Volume paye, retenu a part : ni total, ni majorations.
                    jour.DureeConge = DureeDuModele(modele[index]);
                }
            }
        }

        // Un jour ferie chome est paye au volume prevu : on lui donne les
        // horaires du modele, faute de quoi la journee vaudrait zero heure et
        // creuserait le manque du mois. Le client affiche ces heures en rouge,
        // pour marquer qu'elles ne sont pas reellement travaillees.
        if (appliquerPriseEnCharge)
        {
            AppliquerFeries(semaine, ChargerHorairesTypes().ModelePour(anneeIso, numero));
        }

        return semaine;
    }

    /// <summary>
    /// Marque les journees feriees chomees et retient le volume horaire prevu.
    ///
    /// Les champs d'horaires restent vides : la journee n'est pas travaillee,
    /// seul son montant est du. Le volume vient du modele, qui sert a la fois
    /// au paiement et a l'affichage en rouge de la duree.
    ///
    /// Une journee feriee effectivement travaillee garde ses horaires, et les
    /// majorations s'y appliquent normalement. Seules les journees vides sont
    /// concernees, et jamais celles qui portent un arret, un conge ou une
    /// journee de solidarite.
    /// </summary>
    private static void AppliquerFeries(SemaineTravail semaine, IReadOnlyList<HorairesJour>? modele)
    {
        if (modele is null)
        {
            return;
        }

        for (var index = 0; index < semaine.Jours.Count && index < modele.Count; index++)
        {
            var jour = semaine.Jours[index];

            if (jour.Arrivee is not null || jour.Depart is not null
                || jour.Maladie || jour.Conge || jour.Solidarite)
            {
                continue;
            }

            if (!JoursFeries.EstFerie(jour.Date))
            {
                continue;
            }

            var defaut = modele[index];

            if (defaut.EstVide)
            {
                continue;
            }

            // Paye, mais pas travaille : la marque sert aux totaux, et la duree
            // retenue a l'affichage. Les horaires ne sont pas recopies, sinon
            // vider un ferie ne tiendrait jamais.
            jour.FeriePaye = true;
            jour.DureeFerie = DureeDuModele(defaut);
        }
    }

    /// <summary>Duree travaillee que representent des horaires types.</summary>
    private static TimeSpan DureeDuModele(HorairesJour defaut)
    {
        if (defaut.Arrivee is not TimeOnly arrivee || defaut.Depart is not TimeOnly depart)
        {
            return TimeSpan.Zero;
        }

        var pause = TimeSpan.Zero;

        if (defaut.PauseDebut is TimeOnly debut && defaut.PauseFin is TimeOnly fin && fin > debut)
        {
            pause = fin - debut;
        }

        var duree = depart - arrivee - pause;
        return duree < TimeSpan.Zero ? TimeSpan.Zero : duree;
    }

    /// <summary>
    /// Enregistre une semaine complete : le contrat effectif et les sept journees.
    /// Les donnees existantes sont remplacees, dans une seule transaction.
    /// </summary>
    public void Enregistrer(SemaineTravail semaine)
    {
        ArgumentNullException.ThrowIfNull(semaine);

        using var connexion = Ouvrir();
        using var transaction = connexion.BeginTransaction();

        using (var commande = connexion.CreateCommand())
        {
            commande.Transaction = transaction;
            commande.CommandText = """
                INSERT INTO semaines (annee_iso, numero, contrat_minutes)
                VALUES ($annee, $numero, $contrat)
                ON CONFLICT (annee_iso, numero)
                DO UPDATE SET contrat_minutes = excluded.contrat_minutes;
                """;
            commande.Parameters.AddWithValue("$annee", semaine.AnneeIso);
            commande.Parameters.AddWithValue("$numero", semaine.Numero);
            commande.Parameters.AddWithValue("$contrat", semaine.ContratHebdomadaireMinutes);
            commande.ExecuteNonQuery();
        }

        for (var index = 0; index < semaine.Jours.Count; index++)
        {
            var jour = semaine.Jours[index];

            using var commande = connexion.CreateCommand();
            commande.Transaction = transaction;
            commande.CommandText = """
                INSERT INTO journees (annee_iso, numero, jour, arrivee, pause_debut, pause_fin, depart, maladie, conge, solidarite)
                VALUES ($annee, $numero, $jour, $arrivee, $pauseDebut, $pauseFin, $depart, $maladie, $conge, $solidarite)
                ON CONFLICT (annee_iso, numero, jour)
                DO UPDATE SET
                    arrivee = excluded.arrivee,
                    pause_debut = excluded.pause_debut,
                    pause_fin = excluded.pause_fin,
                    depart = excluded.depart,
                    maladie = excluded.maladie,
                    solidarite = excluded.solidarite,
                    conge = excluded.conge;
                """;
            commande.Parameters.AddWithValue("$annee", semaine.AnneeIso);
            commande.Parameters.AddWithValue("$numero", semaine.Numero);
            commande.Parameters.AddWithValue("$jour", index);
            commande.Parameters.AddWithValue("$arrivee", EnParametre(jour.Arrivee));
            commande.Parameters.AddWithValue("$pauseDebut", EnParametre(jour.PauseDebut));
            commande.Parameters.AddWithValue("$pauseFin", EnParametre(jour.PauseFin));
            commande.Parameters.AddWithValue("$depart", EnParametre(jour.Depart));
            commande.Parameters.AddWithValue("$maladie", jour.Maladie ? 1 : 0);
            commande.Parameters.AddWithValue("$solidarite", jour.Solidarite ? 1 : 0);
            commande.Parameters.AddWithValue("$conge", jour.Conge ? 1 : 0);
            commande.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>
    /// Nombre de jours de conges payes pris dans la periode d'acquisition en
    /// cours : du 1er juin au 31 mai. Seules les semaines enregistrees comptent,
    /// et seulement jusqu'a aujourd'hui.
    /// </summary>
    public int CompterCongesPeriode(DateOnly? reference = null)
    {
        var aujourdhui = reference ?? DateOnly.FromDateTime(DateTime.Today);
        var debut = Conges.DebutPeriode(aujourdhui);

        var (anneeDebut, numeroDebut) = SemaineTravail.SemaineIsoDe(debut);
        var lundi = SemaineTravail.LundiDeLaSemaine(anneeDebut, numeroDebut);

        var jours = 0;

        for (var courant = lundi; courant <= aujourdhui; courant = courant.AddDays(7))
        {
            var (anneeIso, numero) = SemaineTravail.SemaineIsoDe(courant);

            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                continue;
            }

            jours += semaine.Jours.Count(j => j.Conge && j.Date >= debut && j.Date <= aujourdhui);
        }

        return jours;
    }

    /// <summary>Nombre de jours de conges payes poses sur les 52 dernieres semaines.</summary>
    /// Seules les semaines enregistrees peuvent en contenir : une semaine
    /// jamais saisie n'a pas de conge.
    /// </summary>
    public int CompterConges(int nombreDeSemaines = 52)
    {
        var (anneeCourante, numeroCourant) = SemaineTravail.SemaineIsoDe(DateOnly.FromDateTime(DateTime.Today));
        var lundiCourant = SemaineTravail.LundiDeLaSemaine(anneeCourante, numeroCourant);

        var jours = 0;

        for (var decalage = nombreDeSemaines - 1; decalage >= 0; decalage--)
        {
            var lundi = lundiCourant.AddDays(-7 * decalage);
            var (anneeIso, numero) = SemaineTravail.SemaineIsoDe(lundi);

            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                continue;
            }

            jours += semaine.Jours.Count(j => j.Conge);
        }

        return jours;
    }

    /// <summary>Liste des semaines enregistrees, de la plus recente a la plus ancienne.</summary>
    public IReadOnlyList<(int AnneeIso, int Numero)> ListerSemaines()
    {
        using var connexion = Ouvrir();
        using var commande = connexion.CreateCommand();
        commande.CommandText = """
            SELECT annee_iso, numero FROM semaines
            ORDER BY annee_iso DESC, numero DESC;
            """;

        using var lecteur = commande.ExecuteReader();
        var liste = new List<(int, int)>();

        while (lecteur.Read())
        {
            liste.Add((lecteur.GetInt32(0), lecteur.GetInt32(1)));
        }

        return liste;
    }

    /// <summary>
    /// Total des heures travaillees sur un mois civil.
    ///
    /// Toutes les semaines du mois sont prises en compte, y compris celles
    /// qui n'ont jamais ete enregistrees : elles sont alors remplies avec le
    /// modele d'horaires, exactement comme le fait la feuille de temps.
    /// Le total affiche correspond donc bien a ce que le client voit.
    /// </summary>
    public TimeSpan TotalDuMois(int annee, int mois)
    {
        var premier = new DateOnly(annee, mois, 1);
        var dernier = premier.AddMonths(1).AddDays(-1);

        // Semaines ISO qui touchent le mois : au plus six.
        var semaines = new HashSet<(int AnneeIso, int Numero)>();

        for (var jour = premier; jour <= dernier; jour = jour.AddDays(1))
        {
            semaines.Add(SemaineTravail.SemaineIsoDe(jour));
        }

        var types = ChargerHorairesTypes();
        var total = TimeSpan.Zero;

        foreach (var (anneeIso, numero) in semaines)
        {
            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                semaine = SemaineTravail.Creer(anneeIso, numero);
                AppliquerModele(semaine, types.ModelePour(anneeIso, numero));
                AppliquerFeries(semaine, types.ModelePour(anneeIso, numero));
            }

            foreach (var jour in semaine.Jours)
            {
                // Un arret, un jour ferie chome, un conge paye : rien de tout
                // cela n'est du temps de travail effectif.
                if (jour.Maladie || jour.MaladieNonPayee || jour.FeriePaye || jour.Conge)
                {
                    continue;
                }

                if (jour.Date.Year == annee && jour.Date.Month == mois)
                {
                    total += jour.DureeTravaillee ?? TimeSpan.Zero;
                }
            }
        }

        return total;
    }

    /// <summary>
    /// Solde des heures sur les 52 dernieres semaines, semaine courante incluse.
    ///
    /// Retourne deux valeurs distinctes :
    ///   - Supplementaires : cumul de ce qui depasse le seuil legal de 35 h.
    ///     Un contrat de 36 h 45 en produit 1 h 45 par semaine, meme lorsque
    ///     le client ne fait ni plus ni moins que son contrat.
    ///   - Ecart : difference avec le contrat du client. Negatif en cas de
    ///     manque, positif en cas de surplus.
    ///
    /// Les semaines jamais saisies comptent avec le modele d'horaires, et
    /// avec le contrat de la fiche client, comme pour le total du mois.
    /// </summary>
    public (TimeSpan Supplementaires, TimeSpan Manquantes, TimeSpan Total, int Conges, int Maladie, DetailMajorations Majorees, TimeSpan Paye, TimeSpan Solidarite, TimeSpan Ferie, TimeSpan CongePaye, TimeSpan MaladiePayee) SoldeCumule(int contratParDefautMinutes, DateOnly? debutContrat = null, int nombreDeSemaines = 52)
    {
        var (anneeCourante, numeroCourant) = SemaineTravail.SemaineIsoDe(DateOnly.FromDateTime(DateTime.Today));

        var lundiCourant = SemaineTravail.LundiDeLaSemaine(anneeCourante, numeroCourant);
        var types = ChargerHorairesTypes();

        var supplementaires = TimeSpan.Zero;
        var manquantes = TimeSpan.Zero;
        var total = TimeSpan.Zero;
        var conges = 0;
        var maladie = 0;
        var paye = TimeSpan.Zero;
        var solidarite = TimeSpan.Zero;
        var ferie = TimeSpan.Zero;
        var congePaye = TimeSpan.Zero;
        var maladiePayee = TimeSpan.Zero;
        var majorees = DetailMajorations.Aucune;

        for (var decalage = nombreDeSemaines - 1; decalage >= 0; decalage--)
        {
            var lundi = lundiCourant.AddDays(-7 * decalage);

            // Semaine entierement anterieure au contrat : elle ne compte pas.
            // Sans cela, un client embauche en mars trainerait un manque pour
            // janvier et fevrier.
            if (debutContrat is { } debut && lundi.AddDays(6) < debut)
            {
                continue;
            }

            var (anneeIso, numero) = SemaineTravail.SemaineIsoDe(lundi);

            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                // Modele d'horaires vide : la semaine ne prevoit aucune heure.
                // La compter creerait un manque artificiel de tout le contrat,
                // repete sur cinquante semaines.
                if (types.EstVide)
                {
                    continue;
                }

                semaine = SemaineTravail.Creer(anneeIso, numero);
                semaine.ContratHebdomadaireMinutes = contratParDefautMinutes;
                AppliquerModele(semaine, types.ModelePour(anneeIso, numero));
                AppliquerFeries(semaine, types.ModelePour(anneeIso, numero));
            }

            Cumuler(semaine, ref supplementaires, ref manquantes);

            total += semaine.TotalTravaille;
            paye += semaine.TotalPaye;
            solidarite += semaine.TotalSolidarite;
            ferie += semaine.TotalFeriePaye;
            congePaye += semaine.TotalCongePaye;
            maladiePayee += semaine.TotalMaladiePayee;
            majorees = majorees.Plus(semaine.Detail);
            conges += semaine.Jours.Count(j => j.Conge);
            maladie += semaine.Jours.Count(j => j.Maladie);
        }

        return (supplementaires, manquantes, total, conges, maladie, majorees, paye, solidarite, ferie, congePaye, maladiePayee);
    }

    /// <summary>
    /// Bilan d'un mois civil : heures au-dela de 35 h d'un cote, heures
    /// manquantes par rapport au contrat de l'autre.
    /// </summary>
    /// <summary>
    /// Heures payees d'un mois : le travail effectif, moins les journees de
    /// solidarite qui ne sont pas payees, plus les jours feries chomes et les
    /// conges payes qui le sont. Ce sont elles qui produisent le salaire.
    /// </summary>
    public TimeSpan TotalDuMoisPaye(int annee, int mois) =>
        TotalDuMois(annee, mois) - TotalDuMoisSolidarite(annee, mois)
        + TotalDuMoisFerie(annee, mois) + TotalDuMoisConge(annee, mois)
        + TotalDuMoisMaladie(annee, mois);

    /// <summary>
    /// Heures d'arret maladie pris en charge sur un mois : payees, mais non
    /// travaillees. Les jours de carence en sont exclus.
    /// </summary>
    public TimeSpan TotalDuMoisMaladie(int annee, int mois)
    {
        var premier = new DateOnly(annee, mois, 1);
        var dernier = premier.AddMonths(1).AddDays(-1);

        var semaines = new HashSet<(int AnneeIso, int Numero)>();

        for (var jour = premier; jour <= dernier; jour = jour.AddDays(1))
        {
            semaines.Add(SemaineTravail.SemaineIsoDe(jour));
        }

        var types = ChargerHorairesTypes();
        var total = TimeSpan.Zero;

        foreach (var (anneeIso, numero) in semaines)
        {
            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                semaine = SemaineTravail.Creer(anneeIso, numero);
                AppliquerModele(semaine, types.ModelePour(anneeIso, numero));
                AppliquerFeries(semaine, types.ModelePour(anneeIso, numero));
            }

            foreach (var jour in semaine.Jours)
            {
                if (!jour.Maladie || jour.MaladieNonPayee)
                {
                    continue;
                }

                if (jour.Date.Year == annee && jour.Date.Month == mois)
                {
                    total += jour.DureeTravaillee ?? jour.DureeMaladie;
                }
            }
        }

        return total;
    }

    /// <summary>
    /// Heures de conge paye d'un mois : payees, mais non travaillees. Elles
    /// couvrent le contrat sans entrer dans le total du mois.
    /// </summary>
    public TimeSpan TotalDuMoisConge(int annee, int mois)
    {
        var premier = new DateOnly(annee, mois, 1);
        var dernier = premier.AddMonths(1).AddDays(-1);

        var semaines = new HashSet<(int AnneeIso, int Numero)>();

        for (var jour = premier; jour <= dernier; jour = jour.AddDays(1))
        {
            semaines.Add(SemaineTravail.SemaineIsoDe(jour));
        }

        var types = ChargerHorairesTypes();
        var total = TimeSpan.Zero;

        foreach (var (anneeIso, numero) in semaines)
        {
            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                semaine = SemaineTravail.Creer(anneeIso, numero);
                AppliquerModele(semaine, types.ModelePour(anneeIso, numero));
                AppliquerFeries(semaine, types.ModelePour(anneeIso, numero));
            }

            foreach (var jour in semaine.Jours)
            {
                if (!jour.Conge || jour.MaladieNonPayee)
                {
                    continue;
                }

                if (jour.Date.Year == annee && jour.Date.Month == mois)
                {
                    total += jour.DureeTravaillee ?? jour.DureeConge;
                }
            }
        }

        return total;
    }

    /// <summary>
    /// Heures de ferie chome d'un mois : payees, mais non travaillees. Elles
    /// couvrent le contrat sans entrer dans le total du mois.
    /// </summary>
    public TimeSpan TotalDuMoisFerie(int annee, int mois)
    {
        var premier = new DateOnly(annee, mois, 1);
        var dernier = premier.AddMonths(1).AddDays(-1);

        var semaines = new HashSet<(int AnneeIso, int Numero)>();

        for (var jour = premier; jour <= dernier; jour = jour.AddDays(1))
        {
            semaines.Add(SemaineTravail.SemaineIsoDe(jour));
        }

        var types = ChargerHorairesTypes();
        var total = TimeSpan.Zero;

        foreach (var (anneeIso, numero) in semaines)
        {
            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                semaine = SemaineTravail.Creer(anneeIso, numero);
                AppliquerModele(semaine, types.ModelePour(anneeIso, numero));
                AppliquerFeries(semaine, types.ModelePour(anneeIso, numero));
            }

            foreach (var jour in semaine.Jours)
            {
                if (!jour.FeriePaye || jour.MaladieNonPayee)
                {
                    continue;
                }

                if (jour.Date.Year == annee && jour.Date.Month == mois)
                {
                    total += jour.DureeTravaillee ?? jour.DureeFerie;
                }
            }
        }

        return total;
    }

    /// <summary>Heures de solidarite d'un mois : travaillees, non payees.</summary>
    public TimeSpan TotalDuMoisSolidarite(int annee, int mois)
    {
        var premier = new DateOnly(annee, mois, 1);
        var dernier = premier.AddMonths(1).AddDays(-1);

        var semaines = new HashSet<(int AnneeIso, int Numero)>();

        for (var jour = premier; jour <= dernier; jour = jour.AddDays(1))
        {
            semaines.Add(SemaineTravail.SemaineIsoDe(jour));
        }

        var types = ChargerHorairesTypes();
        var total = TimeSpan.Zero;

        foreach (var (anneeIso, numero) in semaines)
        {
            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                semaine = SemaineTravail.Creer(anneeIso, numero);
                AppliquerModele(semaine, types.ModelePour(anneeIso, numero));
                AppliquerFeries(semaine, types.ModelePour(anneeIso, numero));
            }

            foreach (var jour in semaine.Jours)
            {
                if (!jour.Solidarite || jour.MaladieNonPayee)
                {
                    continue;
                }

                if (jour.Date.Year == annee && jour.Date.Month == mois)
                {
                    total += jour.DureeTravaillee ?? TimeSpan.Zero;
                }
            }
        }

        return total;
    }

    /// <summary>
    /// Manque d'un mois civil, mesure par mensualisation.
    ///
    /// Un mois doit representer 35 h ramenees sur douze mois, soit 151,67 h.
    /// C'est la reference de la paie, la meme que celle du taux horaire : le
    /// contrat du client, lui, n'est qu'informatif. La reference ne depend ni
    /// du nombre de semaines que contient le mois, ni des semaines a cheval.
    ///
    /// Un mois sans manque renvoie zero : le surplus n'est pas reporting.
    /// </summary>
    public TimeSpan ManqueDuMois(int annee, int mois)
    {
        var mensualisation = TimeSpan.FromHours(Mensualisation.Heures);

        // Le ferie chome, le conge paye et l'arret pris en charge couvrent le
        // contrat, meme s'ils ne comptent pas comme travail effectif : ils ne
        // doivent pas creuser le manque.
        var couvert = TotalDuMois(annee, mois) + TotalDuMoisFerie(annee, mois)
            + TotalDuMoisConge(annee, mois) + TotalDuMoisMaladie(annee, mois);

        var manque = mensualisation - couvert;

        return manque > TimeSpan.Zero ? manque : TimeSpan.Zero;
    }

    public (TimeSpan Supplementaires, TimeSpan Manquantes) BilanDuMois(int annee, int mois, int contratParDefautMinutes)
    {
        var premier = new DateOnly(annee, mois, 1);
        var dernier = premier.AddMonths(1).AddDays(-1);

        var semaines = new HashSet<(int AnneeIso, int Numero)>();

        for (var jour = premier; jour <= dernier; jour = jour.AddDays(1))
        {
            semaines.Add(SemaineTravail.SemaineIsoDe(jour));
        }

        var types = ChargerHorairesTypes();
        var supplementaires = TimeSpan.Zero;
        var manquantes = TimeSpan.Zero;

        foreach (var (anneeIso, numero) in semaines)
        {
            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                if (types.EstVide)
                {
                    continue;
                }

                semaine = SemaineTravail.Creer(anneeIso, numero);
                semaine.ContratHebdomadaireMinutes = contratParDefautMinutes;
                AppliquerModele(semaine, types.ModelePour(anneeIso, numero));
                AppliquerFeries(semaine, types.ModelePour(anneeIso, numero));
            }

            Cumuler(semaine, ref supplementaires, ref manquantes);
        }

        return (supplementaires, manquantes);
    }

    /// <summary>
    /// Ajoute le bilan d'une semaine : au-dela de 35 h ce sont des heures
    /// supplementaires ; en dessous du contrat, des heures manquantes.
    /// Les deux se cumulent separement, sans se compenser.
    /// </summary>
    private static void Cumuler(SemaineTravail semaine, ref TimeSpan supplementaires, ref TimeSpan manquantes)
    {
        var travaille = semaine.TotalTravaille;

        // Le ferie chome couvre le contrat sans etre du travail effectif : il
        // n'ouvre aucune majoration, mais empeche un manque artificiel.
        var couvert = semaine.TotalCouvert;
        var contrat = TimeSpan.FromMinutes(semaine.ContratHebdomadaireMinutes);

        if (travaille > SeuilLegal)
        {
            supplementaires += travaille - SeuilLegal;
        }

        if (couvert < contrat)
        {
            manquantes += contrat - couvert;
        }
    }

    /// <summary>
    /// Equivalent en heures majorees d'un mois : chaque semaine est rattachee
    /// au mois de son lundi, ce qui evite qu'une semaine a cheval soit comptee
    /// deux fois.
    /// </summary>
    public DetailMajorations TotalDuMoisMajorees(int annee, int mois, int contratParDefautMinutes = 2100)
    {
        var premier = new DateOnly(annee, mois, 1);
        var dernier = premier.AddMonths(1).AddDays(-1);

        var types = ChargerHorairesTypes();
        var total = DetailMajorations.Aucune;

        for (var lundi = SemaineTravail.LundiDeLaSemaine(
                 SemaineTravail.SemaineIsoDe(premier).AnneeIso,
                 SemaineTravail.SemaineIsoDe(premier).Numero);
             lundi <= dernier;
             lundi = lundi.AddDays(7))
        {
            // La semaine est chargee en entier : c'est elle qui porte le
            // cumul horaire et decide du passage de 10 % a 25 %. Seules les
            // journees du mois entrent ensuite dans le total.
            var (anneeIso, numero) = SemaineTravail.SemaineIsoDe(lundi);
            var semaine = Charger(anneeIso, numero);

            if (semaine is null)
            {
                semaine = SemaineTravail.Creer(anneeIso, numero);
                semaine.ContratHebdomadaireMinutes = contratParDefautMinutes;
                AppliquerModele(semaine, types.ModelePour(anneeIso, numero));
                AppliquerFeries(semaine, types.ModelePour(anneeIso, numero));
            }

            total = total.Plus(Majorations.Calculer(semaine, premier, dernier));
        }

        return total;
    }

    /// <summary>Recopie le modele d'horaires sur une semaine.</summary>
    private static void AppliquerModele(SemaineTravail semaine, IReadOnlyList<HorairesJour>? modele)
    {
        if (modele is null)
        {
            return;
        }

        for (var index = 0; index < semaine.Jours.Count && index < modele.Count; index++)
        {
            var defaut = modele[index];

            if (defaut.EstVide)
            {
                continue;
            }

            var jour = semaine.Jours[index];
            jour.Arrivee = defaut.Arrivee;
            jour.PauseDebut = defaut.PauseDebut;
            jour.PauseFin = defaut.PauseFin;
            jour.Depart = defaut.Depart;
        }
    }

    /// <summary>
    /// Horaires types du client : cinq modeles, leurs etats d'activation,
    /// et le point de depart du cycle.
    /// </summary>
    public HorairesTypes ChargerHorairesTypes()
    {
        var types = new HorairesTypes();

        using var connexion = Ouvrir();

        using (var commande = connexion.CreateCommand())
        {
            commande.CommandText =
                "SELECT modele, jour, arrivee, pause_debut, pause_fin, depart FROM horaires_defaut;";

            using var lecteur = commande.ExecuteReader();

            while (lecteur.Read())
            {
                var modele = lecteur.GetInt32(0);
                var jour = lecteur.GetInt32(1);

                if (modele < 0 || modele >= HorairesTypes.NombreDeModeles || jour < 0 || jour > 6)
                {
                    continue;
                }

                types.Modeles[modele][jour] = new HorairesJour
                {
                    Arrivee = LireHeure(lecteur, 2),
                    PauseDebut = LireHeure(lecteur, 3),
                    PauseFin = LireHeure(lecteur, 4),
                    Depart = LireHeure(lecteur, 5)
                };
            }
        }

        if (DateOnly.TryParseExact(
                LireReglage("cycle_debut") ?? string.Empty,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var debut))
        {
            types.DebutCycle = debut;
        }

        var actifs = LireReglage("cycle_actifs");

        if (!string.IsNullOrWhiteSpace(actifs))
        {
            for (var index = 0; index < HorairesTypes.NombreDeModeles; index++)
            {
                types.Actifs[index] = actifs.Contains(HorairesTypes.Noms[index]);
            }
        }

        return types;
    }

    /// <summary>Enregistre les cinq modeles et les reglages du cycle.</summary>
    public void EnregistrerHorairesTypes(HorairesTypes types)
    {
        ArgumentNullException.ThrowIfNull(types);

        using var connexion = Ouvrir();
        using var transaction = connexion.BeginTransaction();

        using (var purge = connexion.CreateCommand())
        {
            purge.Transaction = transaction;
            purge.CommandText = "DELETE FROM horaires_defaut;";
            purge.ExecuteNonQuery();
        }

        for (var modele = 0; modele < HorairesTypes.NombreDeModeles; modele++)
        {
            for (var jour = 0; jour < 7; jour++)
            {
                var journee = types.Modeles[modele][jour];

                if (journee.EstVide)
                {
                    continue;
                }

                using var insertion = connexion.CreateCommand();
                insertion.Transaction = transaction;
                insertion.CommandText = """
                    INSERT INTO horaires_defaut (modele, jour, arrivee, pause_debut, pause_fin, depart)
                    VALUES ($modele, $jour, $arrivee, $pauseDebut, $pauseFin, $depart);
                    """;
                insertion.Parameters.AddWithValue("$modele", modele);
                insertion.Parameters.AddWithValue("$jour", jour);
                insertion.Parameters.AddWithValue("$arrivee", EnParametre(journee.Arrivee));
                insertion.Parameters.AddWithValue("$pauseDebut", EnParametre(journee.PauseDebut));
                insertion.Parameters.AddWithValue("$pauseFin", EnParametre(journee.PauseFin));
                insertion.Parameters.AddWithValue("$depart", EnParametre(journee.Depart));
                insertion.ExecuteNonQuery();
            }
        }

        transaction.Commit();

        EcrireReglage(
            "cycle_debut",
            types.DebutCycle?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var actifs = new string(
            Enumerable.Range(0, HorairesTypes.NombreDeModeles)
                .Where(index => types.Actifs[index])
                .Select(index => HorairesTypes.Noms[index])
                .ToArray());

        EcrireReglage("cycle_actifs", actifs);
    }

    /// <summary>Lit un reglage du client, ou null s'il n'existe pas.</summary>
    public string? LireReglage(string cle)
    {
        using var connexion = Ouvrir();
        using var commande = connexion.CreateCommand();
        commande.CommandText = "SELECT valeur FROM reglages WHERE cle = $cle;";
        commande.Parameters.AddWithValue("$cle", cle);

        var valeur = commande.ExecuteScalar();
        return valeur is null or DBNull ? null : (string)valeur;
    }

    /// <summary>Ecrit un reglage, ou le supprime si la valeur est nulle ou vide.</summary>
    public void EcrireReglage(string cle, string? valeur)
    {
        using var connexion = Ouvrir();
        using var commande = connexion.CreateCommand();

        if (string.IsNullOrWhiteSpace(valeur))
        {
            commande.CommandText = "DELETE FROM reglages WHERE cle = $cle;";
            commande.Parameters.AddWithValue("$cle", cle);
            commande.ExecuteNonQuery();
            return;
        }

        commande.CommandText = """
            INSERT INTO reglages (cle, valeur) VALUES ($cle, $valeur)
            ON CONFLICT (cle) DO UPDATE SET valeur = excluded.valeur;
            """;
        commande.Parameters.AddWithValue("$cle", cle);
        commande.Parameters.AddWithValue("$valeur", valeur);
        commande.ExecuteNonQuery();
    }

    private SqliteConnection Ouvrir()
    {
        var connexion = new SqliteConnection(_chaineConnexion);
        connexion.Open();

        // Les cles etrangeres ne sont pas actives par defaut dans SQLite.
        using var pragma = connexion.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();

        return connexion;
    }

    private static object EnParametre(TimeOnly? heure) =>
        heure is TimeOnly valeur
            ? valeur.ToString(FormatHeure, CultureInfo.InvariantCulture)
            : DBNull.Value;

    private static TimeOnly? LireHeure(SqliteDataReader lecteur, int index) =>
        lecteur.IsDBNull(index)
            ? null
            : TimeOnly.ParseExact(lecteur.GetString(index), FormatHeure, CultureInfo.InvariantCulture);
}
