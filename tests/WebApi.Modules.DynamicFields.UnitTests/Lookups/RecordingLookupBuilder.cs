using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;
using soft.square.net.WebApi.Contracts.Lookups;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Lookups;

/// <summary>
/// Records what an <see cref="ILookupModule"/> declares and checks it the way the host does when the module is installed
/// and loaded (the host's engine is internal to the WebApi, which a module's tests do not reference): the name's form,
/// a key, property names that exist on the row type, filter and column limits. <see cref="Run"/> then answers a search
/// and a resolve with the recorded expressions over the declared source, as the host builds them, so a test sees the
/// SQL work. Shared by the unit and the integration tests.
/// </summary>
public sealed partial class RecordingLookupBuilder : ILookupBuilder
{
    public List<IRecordedLookup> Lookups { get; } = [];

    public ILookupDefinitionBuilder<T> For<T>(string name) where T : class
    {
        if (!LookupName().IsMatch(name)) throw new InvalidOperationException($"Lookup name '{name}' is not lowercase a-z, 0-9 and '-'.");
        if (Lookups.Any(l => l.Name == name)) throw new InvalidOperationException($"Lookup '{name}' is declared twice.");
        var lookup = new RecordedLookup<T>(name);
        Lookups.Add(lookup);
        return lookup;
    }

    public RecordedLookup<T> Get<T>(string name) where T : class => (RecordedLookup<T>)Lookups.Single(l => l.Name == name);

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex LookupName();
}

public interface IRecordedLookup
{
    string Name { get; }
    string? RequiredPermission { get; }

    /// <summary>Throws what the host's activation would: a missing key, an unknown property, too many columns.</summary>
    void Check();
}

public sealed class RecordedLookup<T>(string name) : ILookupDefinitionBuilder<T>, IRecordedLookup where T : class
{
    private const int MaxColumns = 8;

    public string Name { get; } = name;
    public string? RequiredPermission { get; private set; }
    public string? LabelText { get; private set; }
    public LambdaExpression? KeyExpression { get; private set; }
    public Expression<Func<T, string>>? TextExpression { get; private set; }
    public Dictionary<string, Expression<Func<T, string>>> CultureTexts { get; } = [];
    public string[] SearchFields { get; private set; } = [];
    public List<Expression<Func<T, bool>>> Wheres { get; } = [];
    public LambdaExpression? Order { get; private set; }
    public List<(string Property, string? Label, string? ValueLookup)> Filters { get; } = [];
    public string[] ColumnNames { get; private set; } = [];
    public Func<IServiceProvider, IQueryable<T>>? SourceFunc { get; private set; }
    public string? ParentProperty { get; private set; }
    public bool FoldsArabic { get; private set; }

    public ILookupDefinitionBuilder<T> Key<TKey>(Expression<Func<T, TKey>> key) { KeyExpression = key; return this; }
    public ILookupDefinitionBuilder<T> Text(Expression<Func<T, string>> text) { TextExpression = text; return this; }
    public ILookupDefinitionBuilder<T> Text(string culture, Expression<Func<T, string>> text) { CultureTexts[culture] = text; return this; }
    public ILookupDefinitionBuilder<T> TextField(string property) { TextExpression = PropertyLambda<string>(property); return this; }
    public ILookupDefinitionBuilder<T> Render(Func<LookupItem, string> render) => this;
    public ILookupDefinitionBuilder<T> SearchOn(params string[] properties) { SearchFields = properties; return this; }
    public ILookupDefinitionBuilder<T> FoldArabic() { FoldsArabic = true; return this; }
    public ILookupDefinitionBuilder<T> Where(Expression<Func<T, bool>> predicate) { Wheres.Add(predicate); return this; }
    public ILookupDefinitionBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> order, bool descending = false) { Order = order; return this; }
    public ILookupDefinitionBuilder<T> ParentField(string property) { ParentProperty = property; return this; }
    public ILookupDefinitionBuilder<T> Hierarchy(string parentProperty, string? leafProperty = null) => throw new NotSupportedException("Not used by these lookups.");
    public ILookupDefinitionBuilder<T> FilterOn(string property, string? label = null, string? valueLookup = null) { Filters.Add((property, label, valueLookup)); return this; }
    public ILookupDefinitionBuilder<T> Columns(params string[] properties) { ColumnNames = properties; return this; }
    public ILookupDefinitionBuilder<T> Permission(string permission) { RequiredPermission = permission; return this; }
    public ILookupDefinitionBuilder<T> Label(string label, string? description = null) { LabelText = label; return this; }
    public ILookupDefinitionBuilder<T> Source(Func<IServiceProvider, IQueryable<T>> source) { SourceFunc = source; return this; }
    public Dictionary<(string Property, string Culture), string> FieldLabels { get; } = [];
    public Dictionary<string, string> ColumnDisplays { get; } = [];
    public ILookupDefinitionBuilder<T> FieldLabel(string property, string culture, string label) { FieldLabels[(property, culture)] = label; return this; }
    public ILookupDefinitionBuilder<T> ColumnDisplay(string property, string display) { ColumnDisplays[property] = display; return this; }

    public void Check()
    {
        if (KeyExpression is null) throw new InvalidOperationException($"Lookup '{Name}' has no key.");
        foreach (var property in SearchFields.Concat(Filters.Select(f => f.Property)).Concat(ColumnNames))
            Property(property);
        if (ParentProperty is not null && Property(ParentProperty).PropertyType != typeof(string))
            throw new InvalidOperationException($"Lookup '{Name}': the parent property '{ParentProperty}' must have the key's type.");
        foreach (var field in SearchFields)
            if (Property(field).PropertyType != typeof(string)) throw new InvalidOperationException($"Lookup '{Name}': search field '{field}' is not text.");
        if (ColumnNames.Length > MaxColumns) throw new InvalidOperationException($"Lookup '{Name}': at most {MaxColumns} columns.");
    }

    /// <summary>A search as the host runs it: the fixed filters, eq filters, a contains search on the search fields, the order, a page.</summary>
    public List<(string Key, string Text)> Search(IServiceProvider services, string? q = null, IReadOnlyDictionary<string, object>? eq = null, int take = 20,
        string? parent = null, string? culture = null, IReadOnlyDictionary<string, string>? containsFilters = null)
    {
        var query = Filtered(services, eq);
        foreach (var (field, value) in containsFilters ?? new Dictionary<string, string>())
        {
            // A text filter's contains, as the host runs it (null never matches).
            if (Filters.All(f => f.Property != field)) throw new ArgumentException($"Lookup '{Name}' does not filter on '{field}'.");
            var x = Expression.Parameter(typeof(T), "x");
            var body = Expression.AndAlso(Expression.NotEqual(Expression.Property(x, field), Expression.Constant(null, typeof(string))),
                Expression.Call(Expression.Property(x, field), typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!, Expression.Constant(value)));
            query = query.Where(Expression.Lambda<Func<T, bool>>(body, x));
        }
        if (parent is not null)
        {
            var p = Expression.Parameter(typeof(T), "x");
            query = query.Where(Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.Property(p, ParentProperty!), Expression.Constant(parent)), p));
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var x = Expression.Parameter(typeof(T), "x");
            var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
            var any = SearchFields.Select(f => (Expression)Expression.AndAlso(
                    Expression.NotEqual(Expression.Property(x, f), Expression.Constant(null, typeof(string))),
                    Expression.Call(Expression.Property(x, f), contains, Expression.Constant(q.Trim()))))
                .Aggregate(Expression.OrElse);
            query = query.Where(Expression.Lambda<Func<T, bool>>(any, x));
        }

        LambdaExpression order = Order ?? TextExpression!;
        var ordered = query.Provider.CreateQuery<T>(Expression.Call(typeof(Queryable), nameof(Queryable.OrderBy),
            [typeof(T), order.ReturnType], query.Expression, Expression.Quote(order)));
        return Project(ordered, culture).Take(take).ToList().Select(p => (p.Key, p.Text)).ToList();
    }

    /// <summary>A resolve as the host runs it: the fixed filters (they apply to resolving too) and the keys.</summary>
    public List<(string Key, string Text)> Resolve(IServiceProvider services, params string[] keys) => ResolveIn(services, null, keys);

    public List<(string Key, string Text)> ResolveIn(IServiceProvider services, string? culture, params string[] keys)
    {
        var keyLambda = (Expression<Func<T, string>>)KeyExpression!;
        var x = keyLambda.Parameters[0];
        var inKeys = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(string)], Expression.Constant(keys), keyLambda.Body);
        var query = Filtered(services, null).Where(Expression.Lambda<Func<T, bool>>(inKeys, x));
        return Project(query, culture).ToList().Select(p => (p.Key, p.Text)).ToList();
    }

    /// <summary>The declared columns of the rows a search with <paramref name="eq"/> returns, by key.</summary>
    public Dictionary<string, Dictionary<string, object?>> ColumnsOf(IServiceProvider services, IReadOnlyDictionary<string, object>? eq = null)
    {
        var keyOf = ((Expression<Func<T, string>>)KeyExpression!).Compile();
        return Filtered(services, eq).ToList().ToDictionary(keyOf, r => ColumnNames.ToDictionary(c => c, c => Property(c).GetValue(r)));
    }

    private IQueryable<T> Filtered(IServiceProvider services, IReadOnlyDictionary<string, object>? eq)
    {
        var query = SourceFunc!(services);
        foreach (var where in Wheres) query = query.Where(where);
        foreach (var (field, value) in eq ?? new Dictionary<string, object>())
        {
            if (Filters.All(f => f.Property != field)) throw new ArgumentException($"Lookup '{Name}' does not filter on '{field}'.");
            var x = Expression.Parameter(typeof(T), "x");
            var body = Expression.Equal(Expression.Property(x, field), Expression.Constant(value, Property(field).PropertyType));
            query = query.Where(Expression.Lambda<Func<T, bool>>(body, x));
        }
        return query;
    }

    private IQueryable<KeyText> Project(IQueryable<T> query, string? culture)
    {
        var keyLambda = (Expression<Func<T, string>>)KeyExpression!;
        var x = keyLambda.Parameters[0];
        var textLambda = culture is not null && CultureTexts.TryGetValue(culture, out var own) ? own : TextExpression!;
        var text = new ParameterSwap(textLambda.Parameters[0], x).Visit(textLambda.Body);
        var init = Expression.MemberInit(Expression.New(typeof(KeyText)),
            Expression.Bind(typeof(KeyText).GetProperty(nameof(KeyText.Key))!, keyLambda.Body),
            Expression.Bind(typeof(KeyText).GetProperty(nameof(KeyText.Text))!, text));
        return query.Select(Expression.Lambda<Func<T, KeyText>>(init, x));
    }

    private Expression<Func<T, TValue>> PropertyLambda<TValue>(string property)
    {
        var x = Expression.Parameter(typeof(T), "x");
        return Expression.Lambda<Func<T, TValue>>(Expression.Property(x, Property(property)), x);
    }

    private PropertyInfo Property(string name) =>
        typeof(T).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
        ?? throw new InvalidOperationException($"Lookup '{Name}': '{name}' is not a property of {typeof(T).Name}.");

    private sealed class KeyText
    {
        public string Key { get; set; } = "";
        public string Text { get; set; } = "";
    }

    private sealed class ParameterSwap(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
