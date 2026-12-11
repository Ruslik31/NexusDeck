using System.Text.Json;

sealed record CatalogFacet(string label, string value, long count);

sealed partial class Deck
{
    static CatalogFacet[] ReadCatalogFacets(JsonElement facets, string field)
    {
        var data = Child(facets, field);
        return data.ValueKind != JsonValueKind.Object
            ? []
            : data.EnumerateObject()
                .Where(x => x.Name.Length is > 0 and <= 120)
                .Select(x => new CatalogFacet(
                    x.Name,
                    x.Name,
                    x.Value.ValueKind == JsonValueKind.Number && x.Value.TryGetInt64(out var n) ? n : 0
                ))
                .OrderBy(x => x.label, StringComparer.OrdinalIgnoreCase)
                .ToArray();
    }

    static object CatalogBool(string field, bool value) =>
        new Dictionary<string, object> { { field, new[] { new { value, op = "EQUALS" } } } };

    static object CatalogClause(string field, string value, string op) =>
        new Dictionary<string, object> { { field, new[] { new { value, op } } } };

    static void ApplyAdvancedCatalogFilters(
        List<object> filter,
        JsonElement request,
        string legacyCategory,
        string legacyTag
    )
    {
        var p = Child(request, "advanced");
        string[] List(string field, string legacy = "") =>
            ArrayOf(Child(p, field))
                .Take(128)
                .Select(x => x.ValueKind == JsonValueKind.String ? (x.GetString() ?? "").Trim() : "")
                .Append(legacy)
                .Where(x => x.Length is > 0 and <= 120 && !x.Any(char.IsControl))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(100)
                .ToArray();
        void Any(string field, string[] options)
        {
            if (options.Length == 1)
                filter.Add(EqualsFilter(field, options[0]));
            else if (options.Length > 1)
                filter.Add(new { filter = options.Select(x => EqualsFilter(field, x)).ToArray(), op = "OR" });
        }
        bool Enabled(string name) => Child(p, name).ValueKind == JsonValueKind.True;
        var adult = CatInput(p, "adult", 10);
        if (adult != "any")
            filter.Add(CatalogBool("adultContent", adult == "only"));
        Any("categoryName", List("categories", legacyCategory));
        Any("languageName", List("languages"));
        var excludes = List("excludeTags")
            .Concat(Enabled("hideTranslations") ? ["Translation"] : Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        foreach (var tag in List("includeTags", legacyTag))
            filter.Add(EqualsFilter("tag", tag));
        foreach (var tag in excludes)
            filter.Add(CatalogClause("tag", tag, "NOT_EQUALS"));
        if (Enabled("vortex"))
            filter.Add(CatalogBool("supportsVortex", true));
        if (Enabled("updated"))
            filter.Add(CatalogBool("hasUpdated", true));
        foreach (
            var (input, field, op) in new[]
            {
                ("title", "name", "WILDCARD"),
                ("description", "description", "MATCHES"),
                ("author", "author", "MATCHES"),
                ("uploader", "uploader", "MATCHES"),
            }
        )
        {
            var term = CatInput(p, input, 100);
            if (term.Length > 0)
                filter.Add(CatalogClause(field, term, op));
        }
        void Range(string field, string input, int multiplier = 1)
        {
            var checks = new List<object>();
            void Bound(string suffix, string op)
            {
                var v = Child(p, input + suffix);
                if (v.ValueKind != JsonValueKind.Number)
                    return;
                if (multiplier == 1)
                {
                    if (v.TryGetInt32(out var n) && n >= 0)
                        checks.Add(new { value = n, op });
                }
                else if (v.TryGetDecimal(out var size) && size >= 0 && size <= int.MaxValue / (decimal)multiplier)
                {
                    checks.Add(new { value = (int)Math.Round(size * multiplier), op });
                }
            }
            Bound("Min", "GTE");
            Bound("Max", "LTE");
            foreach (var check in checks)
                filter.Add(new Dictionary<string, object> { { field, new[] { check } } });
        }
        Range("downloads", "downloads");
        Range("endorsements", "endorsements");
        Range("fileSize", "size", 1000); // Nexus indexes the primary mod file in kilobytes.
    }
}
