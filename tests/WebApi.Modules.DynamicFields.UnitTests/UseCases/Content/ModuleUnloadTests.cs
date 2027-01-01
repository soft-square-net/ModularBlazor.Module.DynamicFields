using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Content;

/// <summary>
/// The module loads in a collectible load context and must unload, with the schema engine (JsonSchema.Net) loaded and
/// used, its cache filled: nothing of the engine may be held by a static outside the module or by the host.
/// </summary>
public class ModuleUnloadTests
{
    /// <summary>
    /// The module's own assemblies and its private packages, loaded in the module's context as the platform loads them;
    /// everything else (the framework, the host-shared WebApi.Contracts and SharedKernel, Ardalis.Specification) comes
    /// from the default context.
    /// </summary>
    private sealed class ModuleContext(string folder) : AssemblyLoadContext("DynamicFields module (test)", isCollectible: true)
    {
        private static readonly string[] Private =
        [
            "soft.square.net.WebApi.Modules.DynamicFields.Core", "soft.square.net.WebApi.Modules.DynamicFields.UseCases",
            "soft.square.net.DynamicFields.Contracts",
            "JsonSchema.Net", "JsonPointer.Net", "Json.More", "Ardalis.Result", "Mediator"
        ];

        protected override Assembly? Load(AssemblyName name)
        {
            if (!Private.Contains(name.Name)) return null;
            var path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }

    [Fact]
    public void TheModuleUnloadsWithTheSchemaEngineLoaded()
    {
        var context = UseTheEngineInAModuleContext(out var engineAssembly);
        engineAssembly.ShouldBe("JsonSchema.Net");

        // As the host does after an unload: GC passes, spread over time while the process keeps working. System.Text.Json
        // keeps the member accessors it emitted for the module's types in a static cache (ReflectionEmitCachingMemberAccessor)
        // for about a second after their last use and drops them on its next use; another serialization stands in for the
        // host's next request.
        var started = DateTime.UtcNow;
        for (var i = 0; context.IsAlive && DateTime.UtcNow - started < TimeSpan.FromSeconds(15); i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            if (!context.IsAlive) break;
            Thread.Sleep(250);
            JsonSerializer.Serialize(new HostWork(i), new JsonSerializerOptions { MaxDepth = 64 + i });
        }

        context.IsAlive.ShouldBeFalse("the module's load context is still referenced after Unload");
    }

    /// <summary>
    /// Loads the module in its own context, checks content with the schema engine there (a node's values, then a tree,
    /// both for a tenant, so the cross-request cache holds compiled versions), and starts unloading. Not inlined: no
    /// reference to the context's types may stay on this frame.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference UseTheEngineInAModuleContext(out string engineAssembly)
    {
        var folder = Path.GetDirectoryName(typeof(FieldSnapshot).Assembly.Location)!;
        var context = new ModuleContext(folder);
        var core = context.LoadFromAssemblyName(typeof(FieldSnapshot).Assembly.GetName());
        var useCases = context.LoadFromAssemblyName(new AssemblyName("soft.square.net.WebApi.Modules.DynamicFields.UseCases"));
        core.ShouldNotBeSameAs(typeof(FieldSnapshot).Assembly);

        // The sample fields, as stored, read by the module's own types.
        var options = (JsonSerializerOptions)core.GetType(typeof(FieldJson).FullName!)!.GetProperty(nameof(FieldJson.Options))!.GetValue(null)!;
        var snapshotType = core.GetType(typeof(FieldSnapshot).FullName!)!;
        var fields = Published();
        object Snapshot(string key) => JsonSerializer.Deserialize(JsonSerializer.Serialize(fields(key, 1), FieldJson.Options), snapshotType, options)!;
        var snapshots = new[] { "post.news", "block.paragraph", "block.image" }.ToDictionary(k => k, Snapshot);

        var engineType = useCases.GetType("soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine.SchemaContentValidator")!;
        var engine = Activator.CreateInstance(engineType, [10])!;

        var values = (System.Collections.ICollection)engineType.GetMethod("ValidateValues")!.Invoke(engine,
            [snapshots["post.news"], Json("""{ "headline": "" }"""), Json("{}"), "tenant-a"])!;
        values.Count.ShouldBe(1);

        // ContentNode is a wire type of DynamicFields.Contracts, loaded in the module's context too.
        var contracts = context.LoadFromAssemblyName(typeof(ContentNode).Assembly.GetName());
        contracts.ShouldNotBeSameAs(typeof(ContentNode).Assembly);
        var nodeType = contracts.GetType(typeof(ContentNode).FullName!)!;
        var root = JsonSerializer.Deserialize(JsonSerializer.Serialize(Post(), FieldJson.Options), nodeType, options)!;
        var resolveType = typeof(Func<,,>).MakeGenericType(typeof(string), typeof(int), snapshotType);
        var resolve = Delegate.CreateDelegate(resolveType, new Resolver(snapshots), typeof(Resolver).GetMethod(nameof(Resolver.Find))!
            .MakeGenericMethod(snapshotType));
        var issues = (System.Collections.ICollection)engineType.GetMethod("Validate")!.Invoke(engine, [root, resolve, "tenant-a"])!;
        issues.Count.ShouldBe(0);
        ((int)engineType.GetProperty("CachedSchemas")!.GetValue(engine)!).ShouldBe(3);
        // The engine's library ran in the module's context, not the test's.
        engineAssembly = context.Assemblies.Single(a => a.GetName().Name == "JsonSchema.Net").GetName().Name!;

        context.Unload();
        return new WeakReference(context);
    }

    /// <summary>Something the host serializes after the unload, with options of its own.</summary>
    private sealed record HostWork(int Pass);

    /// <summary>Resolves the sample versions by key (version 1), typed as the module context's snapshot.</summary>
    private sealed class Resolver(Dictionary<string, object> snapshots)
    {
        public T? Find<T>(string key, int version) where T : class =>
            version == 1 && snapshots.TryGetValue(key, out var s) ? (T)s : null;
    }
}
