namespace MelTime.Core.Agenda;

/// <summary>
/// Une journee de la feuille de temps : quatre horaires saisis, et le calcul qui en decoule.
///
/// Regles appliquees :
///  - les horaires doivent se succeder dans l'ordre du jour :
///    arrivee &lt;= debut de pause &lt;= fin de pause &lt;= depart ;
///  - duree = (depart - arrivee) - (fin de pause - debut de pause) ;
///  - une pause incomplete (debut ou fin manquant) n'est pas deduite ;
///  - une journee sans arrivee ou sans depart ne produit aucun total.
///
/// Le travail de nuit n'est pas accepte : un depart anterieur a l'arrivee
/// rend la journee incoherente, et elle ne produit alors aucun total.
/// </summary>
public sealed class JourneeTravail
{
    public DateOnly Date { get; set; }

    public TimeOnly? Arrivee { get; set; }

    public TimeOnly? PauseDebut { get; set; }

    public TimeOnly? PauseFin { get; set; }

    public TimeOnly? Depart { get; set; }

    /// <summary>
    /// Journee d'arret maladie. Elle n'est pas travaillee, mais elle est
    /// payee selon les horaires prevus : elle ne doit donc pas creer de
    /// manque par rapport au contrat. Ses horaires sont remplis avec le
    /// modele au chargement, ce qui la rend equivalente a une journee
    /// normale pour tous les calculs.
    /// </summary>
    public bool Maladie { get; set; }

    /// <summary>
    /// Journee d'arret dont les heures ne sont pas prises en charge par
    /// l'employeur. Les horaires prevus restent affiches pour information,
    /// mais la duree n'entre pas dans le total de la semaine.
    /// </summary>
    public bool MaladieNonPayee { get; set; }

    /// <summary>
    /// Volume horaire de l'arret maladie, repris du calendrier.
    ///
    /// Un arret n'est pas du temps de travail effectif : ses champs d'horaires
    /// restent vides, et seules ses heures sont retenues, pour les totaux et
    /// l'affichage. Zero si la journee n'en porte pas.
    /// </summary>
    public TimeSpan DureeMaladie { get; set; }

    /// <summary>
    /// Journee de conges payes. Comme l'arret maladie, elle n'est pas
    /// travaillee mais reste payee au volume prevu : elle ne cree donc
    /// aucun manque par rapport au contrat.
    /// </summary>
    public bool Conge { get; set; }

    /// <summary>
    /// Volume horaire du conge paye, repris du calendrier.
    ///
    /// Un conge n'est pas du temps de travail effectif : ses champs d'horaires
    /// restent vides, et seules ses heures payees sont retenues, pour les
    /// totaux et l'affichage.
    /// </summary>
    public TimeSpan DureeConge { get; set; }

    /// <summary>
    /// Journee de solidarite : elle est travaillee, mais les heures ne sont
    /// pas payees.
    ///
    /// Ses heures comptent donc dans le total de la semaine et couvrent le
    /// contrat, mais elles sont retirees du calcul des salaires, et elles ne
    /// peuvent pas produire d'heures supplementaires : on ne majore pas un
    /// temps qui n'est pas remunere.
    /// </summary>
    public bool Solidarite { get; set; }

    /// <summary>
    /// Journee feriee chomee, payee au volume prevu par le calendrier.
    ///
    /// Ses heures ne sont pas du temps de travail effectif : elles ne comptent
    /// ni dans le total de la semaine, ni dans les majorations. Elles sont en
    /// revanche remunerees et couvrent le contrat, sans creer de manque.
    /// </summary>
    public bool FeriePaye { get; set; }

    /// <summary>
    /// Volume horaire du ferie chome, repris du calendrier.
    ///
    /// Les champs d'horaires restent vides : la journee n'est pas travaillee.
    /// Ce volume sert a la payer et a l'afficher en rouge dans la colonne des
    /// durees. Des que des horaires sont saisis, ce sont eux qui font foi :
    /// la journee redevient une journee de travail ordinaire.
    /// </summary>
    public TimeSpan DureeFerie { get; set; }

    /// <summary>Vrai lorsque l'arrivee et le depart sont tous deux saisis.</summary>
    public bool EstComplete => Arrivee is not null && Depart is not null;

    /// <summary>Vrai lorsque le debut et la fin de pause sont tous deux saisis.</summary>
    public bool PauseComplete => PauseDebut is not null && PauseFin is not null;

    /// <summary>Vrai si les horaires renseignes se succedent dans l'ordre attendu.</summary>
    public bool EstChronologique => PremiereIncoherence() is null;

    /// <summary>
    /// Duree de la pause. Zero si elle n'est pas entierement saisie
    /// ou si elle est incoherente.
    /// </summary>
    public TimeSpan DureePause
    {
        get
        {
            if (PauseDebut is not TimeOnly debut || PauseFin is not TimeOnly fin)
            {
                return TimeSpan.Zero;
            }

            return fin > debut ? fin - debut : TimeSpan.Zero;
        }
    }

    /// <summary>
    /// Duree effectivement travaillee.
    /// Null si l'arrivee ou le depart manque, ou si les horaires sont incoherents.
    /// </summary>
    public TimeSpan? DureeTravaillee
    {
        get
        {
            if (Arrivee is not TimeOnly arrivee || Depart is not TimeOnly depart)
            {
                return null;
            }

            if (!EstChronologique)
            {
                return null;
            }

            var duree = depart - arrivee - DureePause;
            return duree < TimeSpan.Zero ? TimeSpan.Zero : duree;
        }
    }

    /// <summary>
    /// Liste les anomalies de la journee. Vide si tout est coherent.
    /// Les messages sont destines a l'utilisateur.
    /// </summary>
    public IReadOnlyList<string> Valider()
    {
        var anomalie = PremiereIncoherence();
        return anomalie is null ? Array.Empty<string>() : new[] { anomalie };
    }

    /// <summary>Vide tous les horaires de la journee.</summary>
    public void Effacer()
    {
        Arrivee = null;
        PauseDebut = null;
        PauseFin = null;
        Depart = null;
    }

    /// <summary>Les quatre horaires dans l'ordre chronologique attendu.</summary>
    private IEnumerable<(string Libelle, TimeOnly? Heure)> Horaires()
    {
        yield return ("arrivée", Arrivee);
        yield return ("début de pause", PauseDebut);
        yield return ("fin de pause", PauseFin);
        yield return ("départ", Depart);
    }

    private string? PremiereIncoherence()
    {
        (string Libelle, TimeOnly Heure)? precedente = null;

        foreach (var (libelle, heure) in Horaires())
        {
            if (heure is not TimeOnly valeur)
            {
                continue;
            }

            if (precedente is { } avant && valeur < avant.Heure)
            {
                return $"L'heure de {libelle} ({valeur:HH:mm}) ne peut pas précéder celle de {avant.Libelle} ({avant.Heure:HH:mm}).";
            }

            precedente = (libelle, valeur);
        }

        return null;
    }
}
