using System.Globalization;
using MelTime.Core.Agenda;
using MelTime.Core.Modeles;

namespace MelTime.Core.Api;

/// <summary>
/// Representation d'une feuille de temps telle qu'elle circule en JSON
/// entre le service et les clients.
/// Les heures sont ecrites « HH:mm » et les durees « hh:mm » : un format
/// explicite, lisible dans un navigateur, sans dependance a un serialiseur.
/// </summary>
public sealed class SemaineApi
{
    public const string FormatHeure = "HH:mm";
    public const string FormatDate = "yyyy-MM-dd";

    public int AnneeIso { get; set; }

    public int Numero { get; set; }

    public string Lundi { get; set; } = string.Empty;

    public int ContratHebdomadaireMinutes { get; set; } = 2100;

    public List<JourApi> Jours { get; set; } = new();

    /// <summary>Total de la semaine, par exemple « 40:00 ».</summary>
    public string TotalTravaille { get; set; } = "00:00";

    /// <summary>
    /// Heures de solidarite comprises dans le total : travaillees, mais
    /// retirees du calcul des salaires.
    /// </summary>
    public string Solidarite { get; set; } = "00:00";

    /// <summary>
    /// Heures de ferie chome comprises dans la periode : payees, mais non
    /// travaillees. Elles ne comptent ni dans le total, ni dans les majorations.
    /// </summary>
    public string Ferie { get; set; } = "00:00";

    /// <summary>
    /// Heures de conge paye comprises dans la periode : payees, mais non
    /// travaillees. Elles ne comptent ni dans le total, ni dans les majorations.
    /// </summary>
    public string CongePaye { get; set; } = "00:00";

    /// <summary>
    /// Heures d arret maladie prises en charge : payees, mais non travaillees.
    /// Elles ne comptent ni dans le total, ni dans les majorations.
    /// </summary>
    public string MaladiePayee { get; set; } = "00:00";

    /// <summary>Heures au-dela du contrat de la semaine, par exemple « 05:00 ».</summary>
    public string HeuresSupplementaires { get; set; } = "00:00";

    /// <summary>
    /// Equivalent en heures non majorees : heures supplementaires a 10 % puis
    /// 25 %, dimanche a 50 %. Multiplie par le taux horaire, il donne le
    /// salaire de la semaine, majorations comprises.
    /// </summary>
    public double HeuresMajorees { get; set; }

    /// <summary>Heures supplementaires majorees de 10 %, par exemple « 04:00 ».</summary>
    public string SupDix { get; set; } = "00:00";

    /// <summary>Heures supplementaires majorees de 25 %, au-dela de 39 h.</summary>
    public string SupVingtCinq { get; set; } = "00:00";

    /// <summary>Heures du dimanche majorees de 50 %.</summary>
    public string Dimanche { get; set; } = "00:00";

    public static SemaineApi Depuis(SemaineTravail semaine, Pays pays = Pays.France)
    {
        ArgumentNullException.ThrowIfNull(semaine);

        var api = new SemaineApi
        {
            AnneeIso = semaine.AnneeIso,
            Numero = semaine.Numero,
            Lundi = semaine.Lundi.ToString(FormatDate, CultureInfo.InvariantCulture),
            ContratHebdomadaireMinutes = semaine.ContratHebdomadaireMinutes,
            TotalTravaille = Durees.Formater(semaine.TotalTravaille),
            Ferie = Durees.Formater(semaine.TotalFeriePaye),
            CongePaye = Durees.Formater(semaine.TotalCongePaye),
            MaladiePayee = Durees.Formater(semaine.TotalMaladiePayee),
            HeuresSupplementaires = Durees.Formater(semaine.HeuresSupplementaires()),
            HeuresMajorees = semaine.HeuresMajorees,
            SupDix = Durees.Formater(semaine.Detail.DureeDix),
            SupVingtCinq = Durees.Formater(semaine.Detail.DureeVingtCinq),
            Dimanche = Durees.Formater(semaine.Detail.DureeDimanche)
        };

        for (var index = 0; index < semaine.Jours.Count; index++)
        {
            var jour = semaine.Jours[index];

            api.Jours.Add(new JourApi
            {
                Index = index,
                Date = jour.Date.ToString(FormatDate, CultureInfo.InvariantCulture),
                Ferie = JoursFeries.EstFerie(pays, jour.Date),
                Maladie = jour.Maladie,
                MaladieNonPayee = jour.MaladieNonPayee,
                Solidarite = jour.Solidarite,
                Conge = jour.Conge,
                Arrivee = EnTexte(jour.Arrivee),
                PauseDebut = EnTexte(jour.PauseDebut),
                PauseFin = EnTexte(jour.PauseFin),
                Depart = EnTexte(jour.Depart),
                // Un ferie chome ou un conge n'a pas d'horaires : sa duree affichee
                // vient du calendrier, et le client la colore.
                Travaille = Durees.Formater(
                    jour.DureeTravaillee
                    ?? (jour.FeriePaye ? jour.DureeFerie : jour.Conge ? jour.DureeConge : null))
            });
        }

        return api;
    }

    /// <summary>Reconstruit le modele de calcul a partir des donnees recues.</summary>
    public SemaineTravail VersModele()
    {
        var semaine = SemaineTravail.Creer(AnneeIso, Numero);
        semaine.ContratHebdomadaireMinutes = ContratHebdomadaireMinutes;

        foreach (var jour in Jours)
        {
            if (jour.Index < 0 || jour.Index >= semaine.Jours.Count)
            {
                continue;
            }

            var cible = semaine.Jours[jour.Index];
            cible.Arrivee = EnHeure(jour.Arrivee);
            cible.PauseDebut = EnHeure(jour.PauseDebut);
            cible.PauseFin = EnHeure(jour.PauseFin);
            cible.Depart = EnHeure(jour.Depart);
            cible.Maladie = jour.Maladie;
            cible.MaladieNonPayee = jour.MaladieNonPayee;
            cible.Solidarite = jour.Solidarite;
            cible.Conge = jour.Conge;
        }

        return semaine;
    }

    private static string? EnTexte(TimeOnly? heure) =>
        heure?.ToString(FormatHeure, CultureInfo.InvariantCulture);

    private static TimeOnly? EnHeure(string? texte) =>
        string.IsNullOrWhiteSpace(texte)
            ? null
            : TimeOnly.TryParseExact(texte, FormatHeure, CultureInfo.InvariantCulture, DateTimeStyles.None, out var heure)
                ? heure
                : null;
}

/// <summary>Une journee dans les echanges JSON.</summary>
public sealed class JourApi
{
    /// <summary>0 = lundi, 6 = dimanche.</summary>
    public int Index { get; set; }

    public string Date { get; set; } = string.Empty;

    /// <summary>
    /// Vrai si la journee est un jour ferie.
    /// Calcule par le serveur selon le pays du client, jamais par le client
    /// lui-meme : la regle vit ainsi a un seul endroit, et un futur client
    /// Android en beneficie sans rien reimplementer.
    /// </summary>
    public bool Ferie { get; set; }

    /// <summary>
    /// Journee d'arret maladie : payee selon les horaires prevus, donc sans
    /// manque par rapport au contrat. Les horaires transmis sont ceux du
    /// modele, et cette marque sert a l'afficher differemment.
    /// </summary>
    public bool Maladie { get; set; }

    /// <summary>
    /// Arret dont les heures ne sont pas payees : les horaires restent
    /// affiches, mais la duree n'entre pas dans le total de la semaine.
    /// </summary>
    public bool MaladieNonPayee { get; set; }

    /// <summary>Journee de conges payes : payee au volume prevu, sans manque.</summary>

    /// <summary>
    /// Journee de solidarite : travaillee, mais non payee. Ses heures comptent
    /// dans le total de la semaine, sans entrer dans le salaire.
    /// </summary>
    public bool Solidarite { get; set; }
    public bool Conge { get; set; }

    public string? Arrivee { get; set; }

    public string? PauseDebut { get; set; }

    public string? PauseFin { get; set; }

    public string? Depart { get; set; }

    /// <summary>Duree travailee, par exemple « 08:00 », ou « — » si la journee est incomplete.</summary>
    public string Travaille { get; set; } = "—";
}
