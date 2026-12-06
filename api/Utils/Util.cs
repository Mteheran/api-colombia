namespace api.Utils
{
    public static class Util
    {
        // Shared names and routes
        public const string CorsPolicyName = "corsApiColombia";

        // Shared per-IP rate limiting policy. Applied to several public resource
        // groups (Holiday, City, Department, ...); they share a single per-IP budget.
        public const string PublicRateLimitPolicy = "publicRateLimit";

        public const string CITY_ROUTE = "City";
        public const string COUNTRY_ROUTE = "Country";
        public const string DEPARTMENT_ROUTE = "Department";
        public const string PRESIDENT_ROUTE = "President";
        public const string HOLIDAY_ROUTE = "Holiday";
        public const string TOURISTIC_ROUTE = "TouristicAttraction";
        public const string REGION = "Region";
        public const string CATEGORY_NATURAL_AREA = "CategoryNaturalArea";
        public const string NATURAL_AREA = "NaturalArea";
        public const string MAP_ROUTE = "Map";
        public const string INVASIVE_SPECIE_ROUTE = "InvasiveSpecie";
        public const string INVASIVE_SPECIES_ROUTE = "InvasiveSpecies";
        public const string NATIVE_COMMUNITY_ROUTE = "NativeCommunity";
        public const string INDIGENOUS_RESERVATION_ROUTE = "IndigenousReservation";
        public const string AIRPORT = "Airport";
        public const string CONSTITUTION_ARTICLE = "ConstitutionArticle";
        public const string RADIO = "Radio";
        public const string TYPICAL_DISH_ROUTE = "TypicalDish";
        public const string TRADITIONAL_FAIR_AND_FESTIVAL_ROUTE = "TraditionalFairAndFestival";
        public const string INTANGIBLE_HERITAGE_ROUTE = "IntangibleHeritage";
        public const string HERITAGE_CITY_ROUTE = "HeritageCity";
        public const string POSTAL_CODE_ROUTE = "PostalCode";
        public const string URBAN_CENTER_ROUTE = "UrbanCenter";
        public const string HIGHER_EDUCATION_INSTITUTION_ROUTE = "HigherEducationInstitution";
        public const string TELEVISION_CHANNEL_ROUTE = "TelevisionChannel";
        public const string VOLCANO_ROUTE = "Volcano";
        public const string METRICS_ROUTE = "metrics";
        public const string API_ROUTE = "api/";
        public const string API_VERSION = "v1/";

        public const string COLOMBIA = "Colombia";
    }
}
