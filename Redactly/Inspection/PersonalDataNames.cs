using System.Collections.Frozen;
using Microsoft.Extensions.Compliance.Classification;

namespace Redactly.Inspection;

/// <summary>
/// Recognizes names that usually contain personal data, in English, Dutch, German and French.
/// </summary>
/// <remarks>
/// Generic names such as <c>Name</c>, <c>Address</c>, <c>Location</c> and <c>UserId</c> are left out on purpose, because they
/// often have another meaning.
/// </remarks>
internal sealed class PersonalDataNames(IReadOnlySet<DataClassification> excludedCategories)
{
    /// <summary>
    /// Names that start with one of these words contain a yes or no, and not the personal data itself.
    /// </summary>
    private static readonly string[] QuestionWords = ["is", "has", "can"];

    /// <summary>
    /// The characters of a number at the end of a name, such as in <c>Email2</c> or <c>PhoneNumber10</c>.
    /// </summary>
    private static readonly char[] Digits = [.. "0123456789"];

    /// <summary>
    /// The built-in names, without separators and regardless of their casing.
    /// </summary>
    private static readonly FrozenDictionary<string, DataClassification> KnownNames = CreateKnownNames();

    /// <summary>
    /// Finds the category for a name, or for the last words of a name. So <c>customer_email</c> and <c>CustomerEmail</c>
    /// are recognized, but <c>EmailCount</c> is not. A number at the end, such as in <c>Email2</c>, is ignored.
    /// </summary>
    public DataClassification? Classify(string name)
    {
        // The number in "Email1" and "Email2" only keeps the names apart. Without it, both are the known name "Email".
        string nameWithoutNumber = name.TrimEnd(Digits);

        IReadOnlyList<string> words = SplitWords(nameWithoutNumber);
        if (words.Count > 1 && QuestionWords.Contains(words[0], StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        for (int index = 0; index < words.Count; index++)
        {
            string candidate = string.Concat(words.Skip(index));
            if (Find(candidate) is { } classification)
            {
                return excludedCategories.Contains(classification) ? null : classification;
            }
        }

        return null;
    }

    /// <summary>
    /// Looks up one or more joined words, such as <c>emailaddress</c>. Returns <c>null</c> for an unknown name.
    /// </summary>
    private static DataClassification? Find(string candidate)
    {
        if (KnownNames.TryGetValue(candidate, out DataClassification classification))
        {
            return classification;
        }

        // Also recognize a simple plural, such as "emails"
        return candidate.EndsWith("s", StringComparison.OrdinalIgnoreCase)
            && KnownNames.TryGetValue(candidate[..^1], out classification)
                ? classification
                : null;
    }

    /// <summary>
    /// Splits a name into words, based on its casing and on characters such as <c>_</c>, <c>-</c> and <c>.</c>.
    /// </summary>
    private static List<string> SplitWords(string name)
    {
        var words = new List<string>();
        int start = 0;

        for (int index = 0; index <= name.Length; index++)
        {
            bool isEnd = index == name.Length || !char.IsLetterOrDigit(name[index]);
            if (isEnd || StartsNewWord(name, index))
            {
                if (index > start)
                {
                    words.Add(name[start..index]);
                }

                start = isEnd ? index + 1 : index;
            }
        }

        return words;
    }

    /// <summary>
    /// Recognizes the start of <c>Email</c> in <c>customerEmail</c>, and the start of <c>Address</c> in <c>IPAddress</c>.
    /// </summary>
    private static bool StartsNewWord(string name, int index)
    {
        if (index == 0 || !char.IsUpper(name[index]))
        {
            return false;
        }

        bool followsAcronym = char.IsUpper(name[index - 1]) && index + 1 < name.Length && char.IsLower(name[index + 1]);
        return !char.IsUpper(name[index - 1]) || followsAcronym;
    }

    /// <summary>
    /// Collects the names of all categories.
    /// </summary>
    private static FrozenDictionary<string, DataClassification> CreateKnownNames()
    {
        var names = new Dictionary<string, DataClassification>(StringComparer.OrdinalIgnoreCase);

        AddPersonalData(names);
        AddSpecialPersonalData(names);

        return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Adds the names for the categories in <see cref="PersonalData"/>.
    /// </summary>
    private static void AddPersonalData(Dictionary<string, DataClassification> names)
    {
        Add(names, PersonalData.Name,
            "firstname", "middlename", "lastname", "fullname", "surname", "givenname", "familyname", "maidenname",
            "voornaam", "achternaam", "tussenvoegsel", "roepnaam", "volledigenaam",
            "vorname", "nachname", "familienname", "geburtsname",
            "prénom", "prenom", "nomdefamille");

        Add(names, PersonalData.Email,
            "email", "emailaddress", "emailaddresses", "mailaddress",
            "emailadres", "emailadressen", "mailadres",
            "emailadresse", "mailadresse",
            "adressemail", "adresseemail", "courriel");

        Add(names, PersonalData.PhoneNumber,
            "phone", "phonenumber", "telephone", "telephonenumber", "mobilenumber", "mobilephone", "cellphone", "faxnumber",
            "telefoon", "telefoonnummer", "mobielnummer",
            "telefon", "telefonnummer", "handynummer", "mobilnummer", "rufnummer",
            "téléphone", "numérodetéléphone", "numerodetelephone");

        Add(names, PersonalData.Address,
            "streetaddress", "homeaddress", "postaladdress", "street", "housenumber", "postalcode", "postcode", "zipcode",
            "straat", "straatnaam", "huisnummer", "woonadres", "postadres",
            "straße", "strasse", "hausnummer", "postleitzahl", "wohnadresse", "anschrift",
            "adressepostale", "codepostal");

        Add(names, PersonalData.BirthDate,
            "birthdate", "dateofbirth", "birthday", "dob",
            "geboortedatum",
            "geburtsdatum", "geburtstag",
            "datedenaissance");

        Add(names, PersonalData.NationalId,
            "nationalid", "nationalidentificationnumber", "socialsecuritynumber", "ssn", "passportnumber", "identitycardnumber",
            "driverlicensenumber", "driverslicensenumber", "drivinglicencenumber",
            "bsn", "burgerservicenummer", "rijksregisternummer", "paspoortnummer", "rijbewijsnummer",
            "personalausweisnummer", "sozialversicherungsnummer", "steueridentifikationsnummer", "reisepassnummer",
            "numérodesécuritésociale", "numerodesecuritesociale", "numérodepasseport", "numerodepasseport");

        Add(names, PersonalData.BankAccount,
            "iban", "ibannumber", "bankaccount", "bankaccountnumber",
            "bankrekening", "bankrekeningnummer", "rekeningnummer", "ibannummer",
            "kontonummer", "bankkonto",
            "comptebancaire", "numérodecompte", "numerodecompte");

        Add(names, PersonalData.PaymentCard,
            "creditcard", "creditcardnumber", "debitcardnumber", "cardnumber", "cardholder", "cardholdername", "cvv", "cvc",
            "creditcardnummer",
            "kreditkarte", "kreditkartennummer",
            "cartedecrédit", "cartedecredit");

        Add(names, PersonalData.IpAddress,
            "ip", "ipaddress", "ipaddresses", "ipv4address", "ipv6address", "clientip", "remoteip",
            "ipadres", "ipadressen",
            "ipadresse",
            "adresseip");

        Add(names, PersonalData.OnlineId,
            "username", "loginname", "cookieid", "deviceid", "advertisingid",
            "gebruikersnaam",
            "benutzername",
            "nomdutilisateur");

        Add(names, PersonalData.Location,
            "latitude", "longitude", "gpscoordinates", "geolocation",
            "breedtegraad", "lengtegraad",
            "breitengrad", "längengrad", "laengengrad");
    }

    /// <summary>
    /// Adds the names for the categories in <see cref="SpecialPersonalData"/>.
    /// </summary>
    private static void AddSpecialPersonalData(Dictionary<string, DataClassification> names)
    {
        Add(names, SpecialPersonalData.EthnicOrigin,
            "ethnicity", "ethnicorigin",
            "etniciteit", "etnischeafkomst",
            "ethnischeherkunft",
            "origineethnique");

        Add(names, SpecialPersonalData.PoliticalOpinion,
            "politicalopinion", "politicalaffiliation",
            "politiekevoorkeur",
            "politischemeinung",
            "opinionpolitique");

        Add(names, SpecialPersonalData.Belief,
            "religion", "religiousbelief",
            "religie", "geloofsovertuiging",
            "konfession", "religionszugehörigkeit", "religionszugehoerigkeit");

        Add(names, SpecialPersonalData.TradeUnionMembership,
            "tradeunion", "tradeunionmembership",
            "vakbond", "vakbondslidmaatschap",
            "gewerkschaft",
            "syndicat");

        Add(names, SpecialPersonalData.Genetic,
            "geneticdata", "dnaprofile", "genetischegegevens", "genetischedaten", "donnéesgénétiques", "donneesgenetiques");

        Add(names, SpecialPersonalData.Biometric,
            "biometricdata", "fingerprintdata", "faceprint", "vingerafdruk", "biometrischegegevens", "fingerabdruck",
            "biometrischedaten", "empreintedigitale");

        Add(names, SpecialPersonalData.Health,
            "diagnosis", "medicalcondition", "medicalhistory", "medicalrecord", "bloodtype", "disability",
            "diagnose", "medischegegevens", "bloedgroep", "ziektebeeld",
            "krankheit", "blutgruppe", "behinderung",
            "groupesanguin", "maladie");

        Add(names, SpecialPersonalData.SexualOrientation,
            "sexualorientation", "sexlife",
            "seksuelegeaardheid", "seksuelevoorkeur",
            "sexuelleorientierung",
            "orientationsexuelle");
    }

    /// <summary>
    /// Adds the names of one category. Fails on a name that is used twice, because it can only have one category.
    /// </summary>
    private static void Add(Dictionary<string, DataClassification> names, DataClassification classification,
        params string[] values)
    {
        foreach (string value in values)
        {
            names.Add(value, classification);
        }
    }
}
