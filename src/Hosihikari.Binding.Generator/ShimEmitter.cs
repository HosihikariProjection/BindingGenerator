using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Hosihikari.Binding.Ir;

namespace Hosihikari.Binding.Generator;

internal static partial class ShimEmitter
{
    private const string SelfParameter = "hs_self";

    /// <summary>
    /// Two carrier types are used as complete members but never defined by any header the
    /// LLAPI surface parses: <c>Puv::SlicedLoader</c> (only forward-declared) and
    /// <c>IClientBlockData</c> (a client-only class Block stores in a unique_ptr).
    /// <c>ll::TypedStorage</c> and <c>unique_ptr</c> destroy their payload, which needs a
    /// complete type; the storage supplies size and alignment, so empty definitions are
    /// enough. A symbol-dispatch surface parses the client tree, where the real definitions
    /// exist, and these would be redefinitions. The link-carrier include set can also pull
    /// the real server-side <c>IClientBlockData.h</c> in (Block's `mClientData` field once
    /// the block headers are in the surface), so the stub is only emitted when no included
    /// header defines it.
    /// </summary>
    private static void AddIncompleteCarrierTypes(List<string> source, string surface)
    {
        if (!string.Equals(surface, "levilamina", StringComparison.Ordinal))
        {
            return;
        }

        source.Add("");
        source.Add("namespace Puv {");
        source.Add("template <typename T0, typename T1, typename T2, typename T3, typename T4>");
        source.Add("class SlicedLoader {};");
        source.Add("}");
        if (
            !source.Any(line =>
                line.StartsWith("#include", StringComparison.Ordinal)
                && line.Contains("IClientBlockData.h", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            source.Add("class IClientBlockData {};");
        }
        // The BDS classes carry no usable RTTI, so a levilamina downcast to a class that has
        // the carrier's component-validated tryGetFromEntity (the actor chain) goes through
        // it; classes without it (ItemStack/ItemInstance over ItemStackBase, for instance)
        // have no runtime check available and fall back to a plain static_cast.
        source.Add("template <typename Target, typename Source>");
        source.Add("Target* hs_levilamina_cast(Source* source)");
        source.Add("{");
        source.Add(
            "    if constexpr (requires { Target::tryGetFromEntity(source->getEntityContext(), false); })"
        );
        source.Add("    {");
        source.Add(
            "        return static_cast<Target*>(Target::tryGetFromEntity(source->getEntityContext(), false));"
        );
        source.Add("    }");
        source.Add("    else");
        source.Add("    {");
        source.Add("        return static_cast<Target*>(source);");
        source.Add("    }");
        source.Add("}");
    }

    public static void Emit(
        IrManifest manifest,
        IReadOnlyList<IrRecord> records,
        string outputDirectory,
        string manifestHash,
        AbiPlan plan,
        string abiHeader,
        string targetModule = "bedrock_server",
        bool resolveByName = false
    )
    {
        HeaderTextCache.Clear();
        StoresCache.Clear();
        CopyAssignableFacts.Clear();
        // The frontend already evaluated `is_copy_assignable_v` for every class on the surface,
        // which is the answer the guard would otherwise approximate from the carrier headers.
        foreach (var declaration in records.OfType<DeclarationRecord>())
        {
            if (declaration.CopyAssignable is { } assignable)
            {
                CopyAssignableFacts[declaration.QualifiedName.TrimStart(':')] = assignable;
            }
        }
        HeaderSearchCache.Clear();
        HeaderIndexCache.Clear();
        foreach (
            var configuration in manifest.Configurations.OrderBy(
                configuration => configuration.Id,
                StringComparer.Ordinal
            )
        )
        {
            if (plan.Functions.Count == 0)
            {
                EmitStub(outputDirectory, configuration.Id, manifestHash);
                continue;
            }

            var declarations = records
                .OfType<DeclarationRecord>()
                .GroupBy(declaration => declaration.Id, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

            foreach (
                var surface in plan
                    .Functions.Select(function => function.Surface)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(surface => surface, StringComparer.Ordinal)
            )
            {
                var functions = plan.FunctionsForSurface(surface)
                    .OrderBy(function => function.Index)
                    .ToList();
                // A guarded copy call has to be a function template: `if constexpr` discards
                // the untaken branch only in a template, and discarding it is the whole point
                // of the guard. The payload becomes the template argument and the name the
                // table entry uses.
                foreach (
                    var function in functions.Where(function => function.TemplateCopyConstruction)
                )
                {
                    function.CppTemplateArgument =
                        function.TemplateCopyPayload ?? function.ClassCppName;
                }

                if (functions.Count == 0)
                {
                    continue;
                }

                EmitSurface(
                    outputDirectory,
                    configuration,
                    surface,
                    manifestHash,
                    functions,
                    plan.IncludesBySurface.TryGetValue(surface, out var includeFunctions)
                        ? includeFunctions
                        : functions,
                    declarations,
                    records,
                    plan.LinkCarrier,
                    plan.LlAllocator,
                    plan.SymbolDispatch,
                    targetModule,
                    manifest,
                    abiHeader,
                    resolveByName
                );
            }
        }
    }

    private static void EmitStub(string outputDirectory, string configuration, string manifestHash)
    {
        var directory = Path.Combine(outputDirectory, "shim", configuration);
        Directory.CreateDirectory(directory);

        var header = new List<string>
        {
            "// <auto-generated/>",
            $"// ir-manifest-sha256: {manifestHash}",
            "#pragma once",
            "",
            "#include <cstdint>",
            "",
            "extern \"C\" {",
            "",
            "struct HosihikariBindingTableV1 {",
            "    std::uint32_t version;",
            "    std::uint32_t size;",
            "};",
            "",
            "const HosihikariBindingTableV1* hosihikari_get_binding_table_v1();",
            "",
            "}",
        };

        var source = new List<string>
        {
            "// <auto-generated/>",
            $"// ir-manifest-sha256: {manifestHash}",
            "#include \"binding_table.h\"",
            "",
            "namespace {",
            "",
            "constexpr HosihikariBindingTableV1 kTable{1, sizeof(HosihikariBindingTableV1)};",
            "",
            "}",
            "",
            "extern \"C\" const HosihikariBindingTableV1* hosihikari_get_binding_table_v1()",
            "{",
            "    return &kTable;",
            "}",
        };

        Write(directory, header, source);
    }

    /// <summary>
    /// The names a refusal is looked up under, outermost first: the payload spelling itself
    /// and every named class nested inside it. A storage spelled
    /// <c>OwnerPtr&lt;EntityContext&gt;</c> reports copyable on the wrapper while the copy
    /// reaches <c>EntityContext</c>, and a container or <c>optional</c> around an incomplete
    /// element answers the same way, so the inner names have to be asked about too — but the
    /// spelling itself has to stay whole, because the guard's <c>P</c> is bound to it and its
    /// completeness is what the first test judges. An argument carrying its elaborated form
    /// (<c>class Experiments</c>) is reduced to the name.
    /// </summary>
    private static IEnumerable<string> RefusalNames(string payload)
    {
        var bare = payload.TrimStart(':');
        if (bare.Length > 0)
        {
            yield return bare;
        }

        foreach (var part in TemplateArguments(bare).SelectMany(AllArguments))
        {
            var nested = part.TrimStart(':');
            if (nested.Length > 0 && !AbiPlan.IsLiteralTemplateArgument(nested))
            {
                yield return nested;
            }
        }
    }

    private static void EmitSurface(
        string outputDirectory,
        IrConfiguration configuration,
        string surface,
        string manifestHash,
        IReadOnlyList<AbiFunction> functions,
        IReadOnlyList<AbiFunction> includeFunctions,
        IReadOnlyDictionary<string, DeclarationRecord> declarations,
        IReadOnlyList<IrRecord> records,
        bool linkCarrier,
        bool llAllocator,
        bool symbolDispatch,
        string targetModule,
        IrManifest manifest,
        string abiHeader,
        bool resolveByName = false
    )
    {
        var directory = Path.Combine(outputDirectory, "shim", configuration.Id, surface);
        Directory.CreateDirectory(directory);
        // Written line-ending-normalised: the ABI header's owner may keep it CRLF on Windows,
        // while the binding repositories hash what Linux checks out. Copying the bytes verbatim
        // makes the hash depend on the platform the emitter ran on.
        File.WriteAllText(
            Path.Combine(directory, "hosihikari_abi.h"),
            File.ReadAllText(abiHeader).Replace("\r\n", "\n")
        );

        var header = new List<string>
        {
            "// <auto-generated/>",
            $"// ir-manifest-sha256: {manifestHash}",
            "#pragma once",
            "",
            "#include \"hosihikari_abi.h\"",
            "",
            "#include <cstddef>",
            "#include <cstdint>",
            "",
            "extern \"C\" {",
            "",
            "struct HosihikariBindingTableV1 {",
            "    std::uint32_t version;",
            "    std::uint32_t size;",
        };

        foreach (var function in functions)
        {
            header.Add($"    {CppFunctionPointer(function)};");
        }

        header.AddRange([
            "};",
            "",
            "HOSIHIKARI_SHIM_EXPORT const HosihikariBindingTableV1* hosihikari_get_binding_table_v1();",
            "HOSIHIKARI_SHIM_EXPORT const char* hosihikari_get_last_error() noexcept;",
        ]);
        if (string.Equals(surface, "endstone", StringComparison.Ordinal))
        {
            header.Add("HOSIHIKARI_SHIM_EXPORT void* hosihikari_endstone_get_server() noexcept;");
            header.Add("HOSIHIKARI_SHIM_EXPORT void* hosihikari_endstone_get_command_map() noexcept;");
            header.Add(
                "HOSIHIKARI_SHIM_EXPORT HosihikariSharedHandle hosihikari_endstone_command_executor_create(void* invoke, void* user_data, void* release) noexcept;"
            );
            header.Add(
                "HOSIHIKARI_SHIM_EXPORT HosihikariSharedHandle hosihikari_endstone_plugin_command_adopt(void* owned) noexcept;"
            );
        }

        header.AddRange(["", "}"]);

        if (symbolDispatch)
        {
            WriteSymbolSurface(
                directory,
                header,
                manifestHash,
                configuration,
                surface,
                functions,
                records,
                targetModule,
                manifest,
                resolveByName
            );
            return;
        }

        var source = new List<string>
        {
            "// <auto-generated/>",
            $"// ir-manifest-sha256: {manifestHash}",
            "#include \"binding_table.h\"",
            "",
            "#include <bit>",
            "#include <bitset>",
            "#include <chrono>",
            "#include <cstddef>",
            "#include <cstdint>",
            "#include <exception>",
            "#include <filesystem>",
            "#include <functional>",
            "#include <memory>",
            "#include <mutex>",
            "#include <new>",
            "#include <optional>",
            "#include <stdexcept>",
            "#include <string>",
            "#include <string_view>",
            "#include <type_traits>",
            "#include <typeindex>",
            "#include <unordered_map>",
            "#include <utility>",
            "#include <variant>",
            "#include <vector>",
        };
        if (llAllocator)
        {
            source.Add("#include \"ll/api/memory/Memory.h\"");
            source.Add("#include \"mc/deps/core/memory/IMemoryAllocator.h\"");
            // Parameters declared as Bedrock::NonOwnerPointer arrive as a shared handle; the
            // helper below rebuilds the pointer from the object's own control block.
            source.Add("#include \"mc/deps/core/utility/EnableNonOwnerReferences.h\"");
            source.Add("#include \"mc/deps/core/utility/NonOwnerPointer.h\"");
        }

        if (string.Equals(surface, "endstone", StringComparison.Ordinal))
        {
            source.Add("#include <cstring>");
            // The Endstone public API relies on declaration order and complete types; the
            // umbrella keeps the generated translation unit equivalent to a plugin build.
            source.Add("#include \"endstone/endstone.hpp\"");
            source.Add("#include \"endstone/detail.h\"");
            // The command map is only reachable through the core server's private field. The
            // accessor below reads it; the macro turns private members public and collides with
            // headers that declare nested classes before any access specifier (the implicit
            // private of a class) and redefine them later under the macro. Those are parsed
            // first, under normal access, and skipped by their include guards: the bedrock
            // associative_adapter and the standard <ranges> (lazy_split_view does exactly this
            // in libc++).
            source.Add("#include \"bedrock/platform/brstd/associative_adapter.h\"");
            source.Add("#include <ranges>");
            source.Add("#define private public");
            source.Add("#include \"endstone/core/server.h\"");
            // The CommandSender-to-Actor caster unwraps an `execute as` origin and names
            // the actor component the level's getActors() populates.
            source.Add("#include \"endstone/core/command/command_origin_wrapper.h\"");
            source.Add("#include \"endstone/core/actor/actor.h\"");
            source.Add("#undef private");
        }
        else
        {
            // The generated bodies forward-declare what their storage uses, so a field's
            // own header has to precede the header that stores it; alphabetical order alone
            // leaves the destructor instantiated over an incomplete type.
            var includes = BuildIncludes(includeFunctions, declarations, manifest, surface)
                .ToList();
            includes = HoistCompletionHeaders(includes, manifest, surface)
                .Concat(includes)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            // Fields whose type the include set does not already cover need their header
            // added. One pass over the members is enough; running the full transitive
            // FieldHeaders walk per declaration re-visits the same graph tens of thousands
            // of times.
            var grouped = records
                .OfType<MemberRecord>()
                .GroupBy(member => member.DeclarationId, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<MemberRecord>)group.ToList(),
                    StringComparer.Ordinal
                );
            var unknown = new HashSet<string>(StringComparer.Ordinal);
            var byQualifiedName = declarations
                .Values.GroupBy(value => value.QualifiedName, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var covered = new HashSet<string>(
                includes.Select(NormalizeInclude),
                StringComparer.OrdinalIgnoreCase
            );
            var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Walk the field graph breadth-first but visit every type once for the whole
            // surface: the same storage type recurs across hundreds of classes.
            var fieldQueue = new Queue<(string Id, bool Acknowledge)>();
            var seenTypes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var declaration in declarations.Values)
            {
                fieldQueue.Enqueue((declaration.Id, false));
            }

            while (fieldQueue.Count > 0)
            {
                var (id, acknowledge) = fieldQueue.Dequeue();
                if (!grouped.TryGetValue(id, out var declarationMembers))
                {
                    continue;
                }

                foreach (var member in declarationMembers)
                {
                    if (member.Kind != "field")
                    {
                        continue;
                    }

                    foreach (var spelling in AbiPlan.TypeMentions(member.Type?.Canonical))
                    {
                        if (!seenTypes.Add(spelling))
                        {
                            continue;
                        }

                        if (!byQualifiedName.TryGetValue(spelling, out var dependency))
                        {
                            var unqualified = spelling[(spelling.LastIndexOf(':') + 1)..];
                            if (unqualified.Length > 0)
                            {
                                unknown.Add(unqualified);
                            }

                            continue;
                        }

                        if (grouped.ContainsKey(dependency.Id))
                        {
                            fieldQueue.Enqueue((dependency.Id, true));
                        }

                        var fieldHeader = dependency.Source?.File;
                        if (string.IsNullOrWhiteSpace(fieldHeader))
                        {
                            // Storage types the IR declares without a source file (typedefs,
                            // wrapper specializations) still have a header named after them.
                            var unqualified = spelling[(spelling.LastIndexOf(':') + 1)..];
                            if (unqualified.Length > 0)
                            {
                                unknown.Add(unqualified);
                            }
                        }
                        else if (covered.Add(NormalizeInclude(fieldHeader)))
                        {
                            missing.Add(NormalizeInclude(fieldHeader));
                        }
                    }
                }
            }

            foreach (var name in unknown)
            {
                if (Environment.GetEnvironmentVariable("HS_DUMP_HEADERS") is not null)
                {
                    Console.Error.WriteLine(
                        $"unknown field type: {name} -> {FindHeaderByName(manifest, surface, name)}"
                    );
                }
                if (FindHeaderByName(manifest, surface, name) is { } missingHeader)
                {
                    missing.Add(NormalizeInclude(missingHeader));
                }
            }

            includes = includes.Concat(missing).ToList();
            includes = OrderByFieldDependencies(
                includes,
                manifest,
                surface,
                declarations
                    .Values.Where(declaration =>
                        !string.IsNullOrWhiteSpace(declaration.Source?.File)
                    )
                    .GroupBy(
                        declaration => NormalizeInclude(declaration.Source!.File),
                        StringComparer.OrdinalIgnoreCase
                    )
                    .ToDictionary(
                        group => group.Key,
                        group => group.ToList(),
                        StringComparer.OrdinalIgnoreCase
                    ),
                grouped,
                unknown
            );
            foreach (var include in includes)
            {
                source.Add($"#include \"{include}\"");
            }
        }

        if (llAllocator)
        {
            source.Add("");
            source.Add("void* operator new(std::size_t size)");
            source.Add("{");
            source.Add(
                "    if (void* block = ::ll::memory::getDefaultAllocator()._allocate(size)) { return block; }"
            );
            source.Add("    throw std::bad_alloc();");
            source.Add("}");
            source.Add("void* operator new[](std::size_t size) { return ::operator new(size); }");
            source.Add("void* operator new(std::size_t size, std::nothrow_t const&) noexcept");
            source.Add("{");
            source.Add("    return ::ll::memory::getDefaultAllocator()._allocate(size);");
            source.Add("}");
            source.Add(
                "void* operator new[](std::size_t size, std::nothrow_t const& tag) noexcept"
            );
            source.Add("{");
            source.Add("    return ::operator new(size, tag);");
            source.Add("}");
            source.Add("void* operator new(std::size_t size, std::align_val_t alignment)");
            source.Add("{");
            source.Add(
                "    if (void* block = ::ll::memory::getDefaultAllocator()._alignedAllocate(size, static_cast<std::size_t>(alignment))) { return block; }"
            );
            source.Add("    throw std::bad_alloc();");
            source.Add("}");
            source.Add(
                "void* operator new[](std::size_t size, std::align_val_t alignment) { return ::operator new(size, alignment); }"
            );
            source.Add("void operator delete(void* block) noexcept");
            source.Add("{");
            source.Add("    if (block) { ::ll::memory::getDefaultAllocator()._release(block); }");
            source.Add("}");
            source.Add(
                "void operator delete[](void* block) noexcept { ::operator delete(block); }"
            );
            source.Add(
                "void operator delete(void* block, std::size_t) noexcept { ::operator delete(block); }"
            );
            source.Add(
                "void operator delete[](void* block, std::size_t) noexcept { ::operator delete(block); }"
            );
            source.Add(
                "void operator delete(void* block, std::nothrow_t const&) noexcept { ::operator delete(block); }"
            );
            source.Add(
                "void operator delete[](void* block, std::nothrow_t const&) noexcept { ::operator delete(block); }"
            );
            source.Add("void operator delete(void* block, std::align_val_t alignment) noexcept");
            source.Add("{");
            source.Add(
                "    if (block) { ::ll::memory::getDefaultAllocator()._alignedRelease(block); }"
            );
            source.Add("}");
            source.Add(
                "void operator delete[](void* block, std::align_val_t alignment) noexcept { ::operator delete(block, alignment); }"
            );
            source.Add(
                "void operator delete(void* block, std::size_t, std::align_val_t alignment) noexcept { ::operator delete(block, alignment); }"
            );
            source.Add(
                "void operator delete[](void* block, std::size_t, std::align_val_t alignment) noexcept { ::operator delete(block, alignment); }"
            );
        }

        AddIncompleteCarrierTypes(source, surface);
        source.Add("");
        source.Add("namespace {");
        source.Add("");
        source.Add("using hosihikari::abi::setLastError;");
        source.Add("using hosihikari::abi::clearLastError;");
        source.Add("thread_local std::string g_stringResult;");
        source.Add("");
        source.Add("// `requires { sizeof(T); }` only degrades to false in a template context; a");
        source.Add("// partial specialization is what makes it one. A non-type template argument");
        source.Add("// (an enumerator, a constant) is handled by the auto form.");
        source.Add("template <auto V, class = void>");
        source.Add("struct hs_is_complete_value : std::false_type {};");
        source.Add("template <auto V>");
        source.Add(
            "struct hs_is_complete_value<V, std::void_t<decltype(sizeof(V))>> : std::true_type {};"
        );
        source.Add("template <class T, class = void>");
        source.Add("struct hs_is_complete : std::false_type {};");
        source.Add("template <class T>");
        source.Add(
            "struct hs_is_complete<T, std::void_t<decltype(sizeof(T))>> : std::true_type {};"
        );
        source.Add("template <class T>");
        source.Add("inline constexpr bool hs_is_complete_v = hs_is_complete<T>::value;");
        source.Add("template <auto V>");
        source.Add(
            "inline constexpr bool hs_is_complete_value_v = hs_is_complete_value<V>::value;"
        );
        source.Add("");
        source.Add("template <class T, class U>");
        source.Add(
            "[[maybe_unused]] std::vector<T> hs_make_vector(U const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<T> result;");
        source.Add("    result.reserve(count);");
        source.Add(
            "    for (std::size_t i = 0; i < count; ++i) { result.push_back(static_cast<T>(data[i])); }"
        );
        source.Add("    return result;");
        source.Add("}");
        source.Add(
            "[[maybe_unused]] inline std::vector<std::string> hs_make_string_vector(HosihikariStringView const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<std::string> result;");
        source.Add("    result.reserve(count);");
        source.Add(
            "    for (std::size_t i = 0; i < count; ++i) { result.emplace_back(data[i].data, data[i].size); }"
        );
        source.Add("    return result;");
        source.Add("}");
        source.Add("struct hs_unique_void_deleter");
        source.Add("{");
        source.Add("    void operator()(void*) const noexcept {}");
        source.Add("};");
        source.Add("template <class T>");
        source.Add("[[maybe_unused]] void const* hs_type_tag()");
        source.Add("{");
        source.Add("    static const int tag = 0;");
        source.Add("    return &tag;");
        source.Add("}");
        source.Add("struct hs_shared_holder_base");
        source.Add("{");
        source.Add("    virtual ~hs_shared_holder_base() = default;");
        source.Add("    virtual std::shared_ptr<const void> hs_share() const = 0;");
        source.Add("    virtual void const* hs_type() const = 0;");
        source.Add("};");
        source.Add("");
        source.Add("template <class T>");
        source.Add("struct hs_shared_holder final : hs_shared_holder_base");
        source.Add("{");
        source.Add(
            "    explicit hs_shared_holder(std::shared_ptr<T> value) : value(std::move(value)) {}"
        );
        source.Add("    std::shared_ptr<T> value;");
        source.Add("    std::shared_ptr<const void> hs_share() const override");
        source.Add("    {");
        source.Add("        return std::shared_ptr<const void>(value, value.get());");
        source.Add("    }");
        source.Add("");
        source.Add("    void const* hs_type() const override { return hs_type_tag<T>(); }");
        source.Add("};");
        source.Add("");
        source.Add("template <class T>");
        source.Add("[[maybe_unused]] void hs_release_shared_holder(void* holder)");
        source.Add("{");
        source.Add("    delete static_cast<hs_shared_holder<T>*>(holder);");
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] HosihikariSharedHandle hs_make_shared_handle(std::shared_ptr<T> value)"
        );
        source.Add("{");
        source.Add("    if (!value) { return HosihikariSharedHandle{nullptr, nullptr, nullptr}; }");
        source.Add("    auto* holder = new hs_shared_holder<T>(std::move(value));");
        source.Add(
            "    return HosihikariSharedHandle{holder, const_cast<void*>(static_cast<void const*>(holder->value.get())), &hs_release_shared_holder<T>};"
        );
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] HosihikariSharedHandle hs_make_non_owner_handle(std::shared_ptr<T> value)"
        );
        source.Add("{");
        source.Add("    if (!value) { return HosihikariSharedHandle{nullptr, nullptr, nullptr}; }");
        source.Add("    void* target = *reinterpret_cast<void**>(value.get());");
        source.Add("    auto* holder = new hs_shared_holder<T>(std::move(value));");
        source.Add(
            "    return HosihikariSharedHandle{holder, target, &hs_release_shared_holder<T>};"
        );
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] std::shared_ptr<T> hs_shared_from_handle(HosihikariSharedHandle handle)"
        );
        source.Add("{");
        source.Add("    if (handle.holder == nullptr) { return {}; }");
        source.Add("    auto* holder = static_cast<hs_shared_holder_base*>(handle.holder);");
        source.Add("    if (holder->hs_type() != hs_type_tag<T>()) {");
        source.Add("        throw std::invalid_argument(\"shared handle type mismatch\");");
        source.Add("    }");
        source.Add("    using Value = std::remove_const_t<T>;");
        source.Add("    auto shared = holder->hs_share();");
        source.Add("    auto* raw = const_cast<Value*>(static_cast<Value const*>(shared.get()));");
        source.Add("    return std::shared_ptr<T>(std::move(shared), raw);");
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] std::weak_ptr<T> hs_weak_from_handle(HosihikariSharedHandle handle)"
        );
        source.Add("{");
        source.Add("    return std::weak_ptr<T>(hs_shared_from_handle<T>(handle));");
        source.Add("}");
        source.Add("");
        // `ListenerBase` stores a `weak_ptr<Mod>`, but the only handle a caller can offer
        // during component start-up comes from `NativeMod::current()` and therefore carries a
        // `NativeMod` tag. The two name the same object (single inheritance, no virtual base),
        // so accept whichever tag arrived instead of demanding one spelling at every call site.
        var needsModHelper = NeedsModWeakHelper(functions);
        if (needsModHelper)
        {
            foreach (var line in ModWeakHelper())
            {
                source.Add(line);
            }
        }

        // Emit the non-owner helper only when a projected function actually takes one. The
        // Endstone surface has no Bedrock namespace at all, and a carrier-free fixture (the
        // real-shim test) has no Bedrock headers either, so naming the type unconditionally
        // fails to compile there even though nothing would call it.
        var needsNonOwnerHelper = functions
            .SelectMany(f => f.Parameters)
            .Any(p => p.NativeType.Contains("NonOwnerPointer", StringComparison.Ordinal));
        if (needsNonOwnerHelper)
        {
            // A Bedrock::NonOwnerPointer parameter is a non-owning view, so it is rebuilt from
            // the object's own control block rather than from the shared handle's.
            source.Add("template <class T>");
            source.Add(
                "[[maybe_unused]] Bedrock::NonOwnerPointer<T> hs_non_owner_from_handle(HosihikariSharedHandle handle)"
            );
            source.Add("{");
            source.Add("    auto shared = hs_shared_from_handle<T>(handle);");
            source.Add("    auto* pointer = const_cast<T*>(shared.get());");
            source.Add("    if (pointer == nullptr) { return Bedrock::NonOwnerPointer<T>{}; }");
            // The carrier's converting constructor reaches the control block through
            // EnableNonOwnerReferences. A merge-dropped base leaves the type without one, and
            // an empty non-owner pointer is the only thing that can stand for it.
            source.Add(
                "    if constexpr (requires { static_cast<Bedrock::EnableNonOwnerReferences const&>(*pointer); })"
            );
            source.Add("    {");
            source.Add("        return Bedrock::NonOwnerPointer<T>(*pointer);");
            source.Add("    }");
            source.Add("    else");
            source.Add("    {");
            source.Add("        return Bedrock::NonOwnerPointer<T>{};");
            source.Add("    }");
            source.Add("}");
            source.Add("");
        }
        source.Add("template <class T>");
        source.Add("struct hs_borrowed_holder");
        source.Add("{");
        source.Add("    std::vector<std::string> strings;");
        source.Add("    std::unique_ptr<T> value;");
        source.Add("};");
        source.Add("");
        source.Add("struct hs_borrowed_entry");
        source.Add("{");
        source.Add("    void* holder;");
        source.Add("    void (*release)(void*);");
        source.Add("};");
        source.Add("");
        source.Add("inline std::mutex hs_borrowedMutex;");
        source.Add("inline std::unordered_map<void*, hs_borrowed_entry> hs_borrowedRegistry;");
        source.Add("");
        source.Add(
            "[[maybe_unused]] inline void hs_register_borrowed(void* target, void* holder, void (*release)(void*))"
        );
        source.Add("{");
        source.Add("    std::lock_guard<std::mutex> lock(hs_borrowedMutex);");
        source.Add("    hs_borrowedRegistry[target] = hs_borrowed_entry{holder, release};");
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add("[[maybe_unused]] void hs_destroy_borrowed_or_delete(void* target)");
        source.Add("{");
        source.Add("    void* holder = nullptr;");
        source.Add("    void (*release)(void*) = nullptr;");
        source.Add("    {");
        source.Add("        std::lock_guard<std::mutex> lock(hs_borrowedMutex);");
        source.Add("        auto it = hs_borrowedRegistry.find(target);");
        source.Add("        if (it != hs_borrowedRegistry.end())");
        source.Add("        {");
        source.Add("            holder = it->second.holder;");
        source.Add("            release = it->second.release;");
        source.Add("            hs_borrowedRegistry.erase(it);");
        source.Add("        }");
        source.Add("    }");
        source.Add("");
        source.Add("    if (release) { release(holder); }");
        source.Add("    else { delete static_cast<T*>(target); }");
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] std::vector<T> hs_make_record_vector(void const* const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<T> result;");
        source.Add("    result.reserve(count);");
        source.Add(
            "    for (std::size_t i = 0; i < count; ++i) { result.push_back(*static_cast<T const*>(data[i])); }"
        );
        source.Add("    return result;");
        source.Add("}");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] std::vector<std::optional<T>> hs_make_optional_record_vector(void const* const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<std::optional<T>> result;");
        source.Add("    result.reserve(count);");
        source.Add(
            "    for (std::size_t i = 0; i < count; ++i) { result.push_back(data[i] ? std::optional<T>(*static_cast<T const*>(data[i])) : std::nullopt); }"
        );
        source.Add("    return result;");
        source.Add("}");
        source.Add("template <class V>");
        source.Add(
            "[[maybe_unused]] std::vector<V> hs_make_variant_vector(void const* const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<V> result;");
        source.Add("    result.reserve(count);");
        source.Add(
            "    for (std::size_t i = 0; i < count; ++i) { result.push_back(*static_cast<V const*>(data[i])); }"
        );
        source.Add("    return result;");
        source.Add("}");
        source.Add("");
        source.Add(
            "[[maybe_unused]] inline std::vector<std::basic_string_view<char>> hs_make_string_view_vector(HosihikariStringView const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<std::basic_string_view<char>> result;");
        source.Add("    result.reserve(count);");
        source.Add(
            "    for (std::size_t i = 0; i < count; ++i) { result.emplace_back(data[i].data, data[i].size); }"
        );
        source.Add("    return result;");
        source.Add("}");
        source.Add("");
        // The game-ref specializations for EntityContext store the object in an
        // optional-based storage record instead of a shared_ptr, so a shared handle has to
        // keep a copy of that record rather than a control block. The shim only ever calls
        // `.get()`-less forms below; the pointee address is the record's own object.
        source.Add("template <class T>");
        source.Add("[[maybe_unused]] void hs_release_game_ref_handle(void* holder)");
        source.Add("{");
        source.Add("    delete static_cast<T*>(holder);");
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] HosihikariSharedHandle hs_make_game_ref_handle(T const& value)"
        );
        source.Add("{");
        source.Add(
            "    if (!static_cast<bool>(value)) { return HosihikariSharedHandle{nullptr, nullptr, nullptr}; }"
        );
        source.Add("    auto* holder = new T(value);");
        source.Add(
            "    return HosihikariSharedHandle{holder, const_cast<void*>(static_cast<void const*>(&*holder)), &hs_release_game_ref_handle<T>};"
        );
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] T const& hs_game_ref_from_handle(HosihikariSharedHandle handle)"
        );
        source.Add("{");
        source.Add(
            "    if (handle.holder == nullptr) { throw std::invalid_argument(\"empty game reference handle\"); }"
        );
        source.Add("    return *static_cast<T const*>(handle.holder);");
        source.Add("}");
        source.Add("");

        // Bodies are pure text from read-only state, so they are generated wide and then
        // appended in declaration order. Writing straight into the shared list would make
        // the output depend on completion order.
        var bodies = new string[functions.Count];
        Parallel.For(
            0,
            functions.Count,
            new ParallelOptions { MaxDegreeOfParallelism = 1 },
            index =>
            {
                var builder = new System.Text.StringBuilder();
                foreach (var line in EmitFunction(functions[index], llAllocator, manifest))
                {
                    builder.Append(line).Append('\n');
                }

                builder.Append('\n');
                bodies[index] = builder.ToString();
            }
        );

        foreach (var body in bodies)
        {
            // The serial loop appended one blank line after each body; keep that separator.
            source.Add(body[..^1]);
        }

        if (string.Equals(surface, "endstone", StringComparison.Ordinal))
        {
            // The command map is only reachable through the private core field; the whole
            // surface shares one server instance, so the downcast is fixed.
            source.Add("[[maybe_unused]] void* hs_endstone_command_map() noexcept");
            source.Add("{");
            source.Add("    try {");
            source.Add(
                "        auto& hs_server = static_cast<::endstone::core::EndstoneServer&>(::endstone::detail::getServer());"
            );
            source.Add("        auto* hs_map = hs_server.command_map_.get();");
            source.Add(
                "        if (hs_map == nullptr) { setLastError(\"command map is not available\"); return nullptr; }"
            );
            source.Add("        return hs_map;");
            source.Add(
                "    } catch (std::exception const& hs_error) { setLastError(hs_error.what()); return nullptr; }"
            );
            source.Add(
                "    catch (...) { setLastError(\"unknown native error\"); return nullptr; }"
            );
            source.Add("}");
            source.Add("");
            // The executor the host delegates to: it marshals the argument vector and calls
            // the managed trampoline; the host owns the allocation through the shared handle.
            source.Add(
                "struct hs_endstone_command_executor final : ::endstone::CommandExecutor"
            );
            source.Add("{");
            source.Add(
                "    using hs_invoke = void (*)(void*, void*, void*, HosihikariStringView const*, std::size_t);"
            );
            source.Add("    hs_invoke invoke;");
            source.Add("    void* user_data;");
            source.Add("    void* release;");
            source.Add(
                "    hs_endstone_command_executor(void* invoke, void* user_data, void* release)"
            );
            source.Add(
                "        : invoke(reinterpret_cast<hs_invoke>(invoke)), user_data(user_data), release(release)"
            );
            source.Add("    {");
            source.Add("    }");
            source.Add("    ~hs_endstone_command_executor() override");
            source.Add("    {");
            source.Add(
                "        if (release != nullptr) { reinterpret_cast<void (*)(void*)>(release)(user_data); }"
            );
            source.Add("    }");
            source.Add(
                "    bool onCommand(::endstone::CommandSender& sender, ::endstone::Command const& command, std::vector<std::string> const& args) override"
            );
            source.Add("    {");
            source.Add("        std::vector<HosihikariStringView> views;");
            source.Add("        views.reserve(args.size());");
            source.Add(
                "        for (auto const& arg : args) { views.push_back(HosihikariStringView{arg.data(), arg.size()}); }"
            );
            source.Add(
                "        invoke(user_data, &sender, const_cast<::endstone::Command*>(&command), views.data(), views.size());"
            );
            source.Add("        return true;");
            source.Add("    }");
            source.Add("};");
            source.Add("");
            source.Add(
                "[[maybe_unused]] HosihikariSharedHandle hs_endstone_command_executor_create(void* invoke, void* user_data, void* release) noexcept"
            );
            source.Add("{");
            source.Add("    try {");
            source.Add(
                "        if (invoke == nullptr) { setLastError(\"command executor invoke pointer is null\"); return {}; }"
            );
            source.Add(
                "        return hs_make_shared_handle(std::static_pointer_cast<::endstone::CommandExecutor>(std::make_shared<hs_endstone_command_executor>(invoke, user_data, release)));"
            );
            source.Add(
                "    } catch (std::exception const& hs_error) { setLastError(hs_error.what()); return {}; }"
            );
            source.Add("    catch (...) { setLastError(\"unknown native error\"); return {}; }");
            source.Add("}");
            source.Add("");
            // `PluginCommand.Create` hands back a raw owned pointer; the tag has to become
            // `Command` because that is what a shared handle's consumers unpack it as.
            source.Add(
                "[[maybe_unused]] HosihikariSharedHandle hs_endstone_plugin_command_adopt(void* owned) noexcept"
            );
            source.Add("{");
            source.Add("    try {");
            source.Add(
                "        if (owned == nullptr) { setLastError(\"plugin command pointer is null\"); return {}; }"
            );
            source.Add(
                "        std::shared_ptr<::endstone::PluginCommand> hs_command(static_cast<::endstone::PluginCommand*>(owned));"
            );
            source.Add(
                "        return hs_make_shared_handle(std::static_pointer_cast<::endstone::Command>(std::move(hs_command)));"
            );
            source.Add(
                "    } catch (std::exception const& hs_error) { setLastError(hs_error.what()); return {}; }"
            );
            source.Add("    catch (...) { setLastError(\"unknown native error\"); return {}; }");
            source.Add("}");
            source.Add("");
        }

        source.Add("const HosihikariBindingTableV1 kTable{");
        source.Add("    std::uint32_t{1},");
        source.Add("    static_cast<std::uint32_t>(sizeof(HosihikariBindingTableV1)),");
        foreach (var function in functions)
        {
            source.Add($"    &{function.CppName}{function.DefinitionSuffix},");
        }

        source.Add("};");
        source.Add("");
        source.Add("}  // namespace");
        source.Add("");

        if (string.Equals(surface, "endstone", StringComparison.Ordinal))
        {
            // The core headers keep namespace-scope globals whose constructors the runtime
            // defines but does not export. Nothing in the generated bodies calls them; the
            // definitions only close the link.
            source.Add("HashedString::HashedString(std::nullptr_t) : last_match_(nullptr) {}");
            source.Add("");
            source.Add("HashedString::HashedString(char const* str)");
            source.Add(
                "    : str_hash_(computeHash(str)), str_(str == nullptr ? std::string{} : std::string{str}), last_match_(nullptr)"
            );
            source.Add("{");
            source.Add("}");
            source.Add("");
            source.Add("RakNet::SystemAddress::SystemAddress()");
            source.Add("{");
            source.Add("    std::memset(static_cast<void*>(this), 0, sizeof(*this));");
            source.Add("    address.addr4.sin_family = AF_INET;");
            source.Add("    systemIndex = static_cast<SystemIndex>(-1);");
            source.Add("}");
            source.Add("");
            source.Add("BaseGameVersion::BaseGameVersion() = default;");
            source.Add("");
        }

        source.Add(
            "extern \"C\" HOSIHIKARI_SHIM_EXPORT const HosihikariBindingTableV1* hosihikari_get_binding_table_v1()"
        );
        source.Add("{");
        source.Add("    return &kTable;");
        source.Add("}");
        source.Add("");
        source.Add(
            "extern \"C\" HOSIHIKARI_SHIM_EXPORT const char* hosihikari_get_last_error() noexcept"
        );
        source.Add("{");
        source.Add("    return hosihikari::abi::lastError();");
        source.Add("}");

        if (string.Equals(surface, "endstone", StringComparison.Ordinal))
        {
            source.Add("");
            source.Add(
                "extern \"C\" HOSIHIKARI_SHIM_EXPORT void* hosihikari_endstone_get_server() noexcept"
            );
            source.Add("{");
            source.Add("    try { return &::endstone::detail::getServer(); }");
            source.Add(
                "    catch (std::exception const& hs_error) { setLastError(hs_error.what()); return nullptr; }"
            );
            source.Add(
                "    catch (...) { setLastError(\"unknown native error\"); return nullptr; }"
            );
            source.Add("}");
            source.Add("");
            source.Add(
                "extern \"C\" HOSIHIKARI_SHIM_EXPORT void* hosihikari_endstone_get_command_map() noexcept"
            );
            source.Add("{");
            source.Add("    return hs_endstone_command_map();");
            source.Add("}");
            source.Add("");
            source.Add(
                "extern \"C\" HOSIHIKARI_SHIM_EXPORT HosihikariSharedHandle hosihikari_endstone_command_executor_create(void* invoke, void* user_data, void* release) noexcept"
            );
            source.Add("{");
            source.Add("    return hs_endstone_command_executor_create(invoke, user_data, release);");
            source.Add("}");
            source.Add("");
            source.Add(
                "extern \"C\" HOSIHIKARI_SHIM_EXPORT HosihikariSharedHandle hosihikari_endstone_plugin_command_adopt(void* owned) noexcept"
            );
            source.Add("{");
            source.Add("    return hs_endstone_plugin_command_adopt(owned);");
            source.Add("}");
        }

        // The IR is produced on Windows, where int64_t prints as "long long" and
        // uint64_t as "unsigned long long". Fixed-width aliases keep the generated
        // C++ type identity portable to libstdc++, where int64_t is "long".
        for (var index = 0; index < source.Count; index++)
        {
            source[index] = source[index]
                .Replace("unsigned long long int", "std::uint64_t", StringComparison.Ordinal)
                .Replace("long long int", "std::int64_t", StringComparison.Ordinal)
                .Replace("unsigned long long", "std::uint64_t", StringComparison.Ordinal)
                .Replace("long long", "std::int64_t", StringComparison.Ordinal);
        }

        Write(directory, header, source);
    }

    private static void Write(string directory, List<string> header, List<string> source)
    {
        File.WriteAllText(
            Path.Combine(directory, "binding_table.h"),
            string.Join("\n", header) + "\n",
            new UTF8Encoding(false)
        );
        File.WriteAllText(
            Path.Combine(directory, "binding_table.cpp"),
            string.Join("\n", source) + "\n",
            new UTF8Encoding(false)
        );
    }

    /// <summary>
    /// Headers that only complete a type another header forward-declares and then uses in
    /// a member signature. The field-dependency pass cannot see those uses and the type may
    /// have no emitted member of its own, so they are named here and emitted first.
    /// </summary>
    private static IEnumerable<string> HoistCompletionHeaders(
        IEnumerable<string> includes,
        IrManifest manifest,
        string surface
    )
    {
        foreach (var header in CompletionHeaders)
        {
            foreach (
                var pin in manifest.Sources.Where(pin =>
                    string.Equals(pin.Surface, surface, StringComparison.Ordinal)
                )
            )
            {
                var full = Path.Combine(pin.Path, header.Replace('/', Path.DirectorySeparatorChar));
                if (Environment.GetEnvironmentVariable("HS_DUMP_HEADERS") is not null)
                {
                    Console.Error.WriteLine($"hoist probe: {full} exists={File.Exists(full)}");
                }
                if (File.Exists(full))
                {
                    yield return header;
                    break;
                }

                // The manifest root is the carrier root; the headers live under src, but
                // the shim includes them relative to that root. Since v26.60.13 the carrier
                // splits the tree per side, so try the side roots before the flat one and
                // spell the include the way the emitter spells every other one.
                var found = false;
                foreach (
                    var (root, prefix) in new[]
                    {
                        (Path.Combine("src", "common", "common"), "common/common/"),
                        (Path.Combine("src", "server", "common"), "server/common/"),
                    }
                )
                {
                    var nested = Path.Combine(
                        pin.Path,
                        root,
                        header.Replace('/', Path.DirectorySeparatorChar)
                    );
                    if (File.Exists(nested))
                    {
                        yield return prefix + header;
                        found = true;
                        break;
                    }
                }
                if (found)
                {
                    break;
                }

                var flat = Path.Combine(
                    pin.Path,
                    "src",
                    header.Replace('/', Path.DirectorySeparatorChar)
                );
                if (File.Exists(flat))
                {
                    yield return header;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Maps a hoisted spelling back to the file it names, trying the same forms the probe
    /// used. The rest of the include set holds absolute paths, so the duplicate has to be
    /// resolved before the two spellings can dedupe.
    /// </summary>
    private static string ResolveHoistedInclude(IrManifest manifest, string surface, string spelling)
    {
        foreach (
            var pin in manifest.Sources.Where(pin =>
                string.Equals(pin.Surface, surface, StringComparison.Ordinal)
            )
        )
        {
            foreach (
                var root in new[]
                {
                    "",
                    Path.Combine("src", "common", "common") + Path.DirectorySeparatorChar,
                    Path.Combine("src", "server", "common") + Path.DirectorySeparatorChar,
                    "src" + Path.DirectorySeparatorChar,
                }
            )
            {
                var candidate = Path.Combine(
                    pin.Path,
                    root + spelling.Replace('/', Path.DirectorySeparatorChar)
                );
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return spelling;
    }

    private static readonly string[] CompletionHeaders =
    [
        // mc/world/item/components/CustomComponentsItemComponent.h forward-declares
        // cereal::ComponentStorageSentinelType and instantiates entt::iterable_adaptor over
        // it in a constructor parameter.
        "mc/deps/cereal/ComponentStorageSentinelType.h",
        // mc/deps/game_refs/GameRefs.h declares GameRefs<IFeature> without a body; the
        // specialization lives here, and WeakRef<IFeature> is destroyed wherever a class
        // that stores it is.
        "mc/world/level/levelgen/feature/gamerefs_feature/GameRefsFeature.h",
        // These headers only forward-declare the stored type, but their defaulted
        // destructor destroys a unique_ptr of it; an emitted destructor needs the complete
        // type. v26.60.13 started emitting the destructors.
        "mc/world/DataDrivenBlockContainer.h",
        "mc/world/ServerWaypoint.h",
        "mc/world/ParticleSystemInterface.h",
        // mc/world/actor/ActorDefinitionDescriptor.h stores an AnimationScriptsDescription,
        // which forward-declares NamedMolangScript and destroys a vector of it through a
        // TypedStorage destructor. The field pass can order ActorDefinitionDescriptor
        // first, which fixes the destructor's instantiation over the incomplete type
        // before the definition header arrives.
        "mc/util/NamedMolangScript.h",
        // The camera packets forward-declare their element and destroy a vector of it
        // through a TypedStorage destructor.
        "mc/entity/components/camera/aimassist/camera_aim_assist_actor_priority/PriorityData.h",
        "mc/deps/shared_types/v1_26_0/camera/CameraSplineDefinition.h",
        // Same shape, found by the shared_types batch: the holder's implicit member or the
        // template's dtor reaches the forward-declared type at a point the field order can
        // put before the definition.
        "mc/config/player_capabilities/ISharedData.h",
        "mc/scripting/commands/ScriptCommandOutput.h",
        "mc/world/events/PlayerCraftRecipeAfterEvent.h",
        "mc/world/events/PlayerCursorItemGrabEvent.h",
        "mc/world/events/PlayerCursorItemReleaseEvent.h",
        "mc/world/level/biome/serialization/BiomeDefinitionData.h",
    ];

    private static IEnumerable<string> BuildIncludes(
        IReadOnlyList<AbiFunction> functions,
        IReadOnlyDictionary<string, DeclarationRecord> declarations,
        IrManifest manifest,
        string surface
    )
    {
        var declarationsByQualifiedName = declarations
            .Values.GroupBy(declaration => declaration.QualifiedName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var includes = new HashSet<string>(StringComparer.Ordinal);

        // A parameter or return spelling can name a type whose only appearance is here
        // (CustomComponentsItemComponent's entt adapter parameter names a sentinel the
        // header itself only forward-declares), so those mentions are dependencies too.
        // Grouped once up front: rescanning every function per declaration is quadratic.
        var functionsByDeclaration = functions
            .SelectMany(function =>
                function.TargetDeclarationId is null
                    ? new[] { (Id: function.DeclarationId, function) }
                    :
                    [
                        (Id: function.DeclarationId, function),
                        (Id: function.TargetDeclarationId, function),
                    ]
            )
            .ToLookup(pair => pair.Id, pair => pair.function, StringComparer.Ordinal);

        foreach (
            var id in functions
                .Select(function => function.DeclarationId)
                .Concat(functions.Select(function => function.TargetDeclarationId).OfType<string>())
                .Distinct(StringComparer.Ordinal)
        )
        {
            if (!declarations.TryGetValue(id, out var declaration))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(declaration.Source?.File))
            {
                includes.Add(declaration.Source!.File);
            }

            foreach (
                var mentioned in functionsByDeclaration[id]
                    .SelectMany(function =>
                        function
                            .Parameters.Select(parameter => parameter.NativeType)
                            .Append(function.NativeReturnType)
                    )
                    .SelectMany(AbiPlan.TypeMentions)
            )
            {
                if (
                    declarationsByQualifiedName.TryGetValue(mentioned, out var mentionedDeclaration)
                    && !string.IsNullOrWhiteSpace(mentionedDeclaration.Source?.File)
                )
                {
                    includes.Add(mentionedDeclaration.Source!.File);
                }
            }

            if (declaration.Template is null)
            {
                continue;
            }

            var visited = new HashSet<string>(StringComparer.Ordinal);
            foreach (var argument in declaration.Template.Arguments)
            {
                if (
                    argument.Complete is false
                    && GameRefArgumentHeader(argument.Value) is { } gameRefHeader
                )
                {
                    // An incomplete OwnerPtr/WeakRef/StackRefResult has no declaration of its
                    // own in the IR, so the include walk cannot find it: name its header and
                    // the GameRefs specialization directly.
                    includes.Add(gameRefHeader);
                    includes.Add("mc/deps/ecs/gamerefs_entity/GameRefsEntity.h");
                }

                if (string.Equals(argument.Kind, "pack", StringComparison.Ordinal))
                {
                    foreach (var part in AbiPlan.PackArgumentParts(argument.Value))
                    {
                        CollectTemplateDependencyIncludes(
                            part,
                            declarationsByQualifiedName,
                            includes,
                            visited
                        );
                    }
                }
                else if (string.Equals(argument.Kind, "type", StringComparison.Ordinal))
                {
                    CollectTemplateDependencyIncludes(
                        argument.Value,
                        declarationsByQualifiedName,
                        includes,
                        visited
                    );
                }
            }
        }

        var normalized = includes
            .Select(NormalizeInclude)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        // A type the IR only ever mentions (a field of a projection, never a declaration of
        // its own) cannot be reached through the declaration walk above. Derived bodies still
        // instantiate its destructor, so the header that names the type by file is added when
        // the carrier tree has one.
        foreach (
            var name in declarations
                .Values.Where(declaration =>
                    string.Equals(declaration.Surface, surface, StringComparison.Ordinal)
                )
                .SelectMany(declaration => declaration.Template?.Arguments ?? [])
                .SelectMany(argument => AbiPlan.PackArgumentParts(argument.Value))
                .SelectMany(AbiPlan.TypeMentions)
                .Where(mentioned => !declarationsByQualifiedName.ContainsKey(mentioned))
                .Distinct(StringComparer.Ordinal)
        )
        {
            // The index is keyed by file name, so the namespace has to come off first.
            if (
                FindHeaderByName(
                    manifest,
                    surface,
                    name[(name.LastIndexOf("::", StringComparison.Ordinal) + 2)..]
                ) is
                { } header
            )
            {
                normalized.Add(NormalizeInclude(header));
            }
        }

        // OwnerPtr, StackRefResult and WeakRef derive from a GameRefs<T> nested type, so a
        // template argument spelled with one needs the EntityContext specialization before
        // the base can form, even though no member names OwnerPtr's own header.
        if (
            normalized.Any(path =>
                path.StartsWith("mc/deps/game_refs/", StringComparison.Ordinal)
                || path.StartsWith("mc/deps/ecs/gamerefs_entity/", StringComparison.Ordinal)
            ) && !normalized.Contains("mc/deps/ecs/gamerefs_entity/GameRefsEntity.h")
        )
        {
            normalized.Add("mc/deps/ecs/gamerefs_entity/GameRefsEntity.h");
        }

        return normalized.OrderBy(file => file, StringComparer.Ordinal);
    }

    /// <summary>Header of a game-reference wrapper the IR records as an incomplete type.</summary>
    private static string? GameRefArgumentHeader(string value)
    {
        var type = AbiPlan.NormalizeTemplateTypeName(value);
        var name = type.Contains('<') ? type[..type.IndexOf('<')] : type;
        return name switch
        {
            "OwnerPtr" => "mc/deps/game_refs/OwnerPtr.h",
            "WeakRef" => "mc/deps/game_refs/WeakRef.h",
            "StackRefResult" => "mc/deps/game_refs/StackRefResult.h",
            _ => null,
        };
    }

    private static void CollectTemplateDependencyIncludes(
        string value,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        HashSet<string> includes,
        HashSet<string> visited
    )
    {
        var type = AbiPlan.NormalizeTemplateTypeName(value);
        if (
            string.IsNullOrWhiteSpace(type)
            || AbiPlan.IsFundamentalTemplateArgument(type)
            || AbiPlan.IsLiteralTemplateArgument(type)
            || !visited.Add(type)
        )
        {
            return;
        }

        // The IR files every specialization under a platform-qualified name, and the header
        // that declares the base template is not reachable through the arguments alone.
        if (type.Contains("brstd::", StringComparison.Ordinal))
        {
            includes.Add("mc/platform/brstd/bitset.h");
        }

        if (declarationsByQualifiedName.TryGetValue(type, out var declaration))
        {
            if (!string.IsNullOrWhiteSpace(declaration.Source?.File))
            {
                includes.Add(declaration.Source!.File);
            }

            if (declaration.Template is not null)
            {
                foreach (var argument in declaration.Template.Arguments)
                {
                    if (string.Equals(argument.Kind, "pack", StringComparison.Ordinal))
                    {
                        foreach (var part in AbiPlan.PackArgumentParts(argument.Value))
                        {
                            CollectTemplateDependencyIncludes(
                                part,
                                declarationsByQualifiedName,
                                includes,
                                visited
                            );
                        }
                    }
                    else if (string.Equals(argument.Kind, "type", StringComparison.Ordinal))
                    {
                        CollectTemplateDependencyIncludes(
                            argument.Value,
                            declarationsByQualifiedName,
                            includes,
                            visited
                        );
                    }
                }
            }

            return;
        }

        if (!AbiPlan.IsStandardOrThirdPartyType(type))
        {
            return;
        }

        var inner = AbiPlan.ExtractTemplateArguments(type);
        if (inner is null)
        {
            return;
        }

        foreach (var part in AbiPlan.SplitTemplateArguments(inner))
        {
            CollectTemplateDependencyIncludes(part, declarationsByQualifiedName, includes, visited);
        }
    }

    private static string NormalizeInclude(string sourceFile)
    {
        var path = sourceFile.Replace('\\', '/').TrimStart('/');
        // The header search reaches src-server through a relative parent path.
        if (path.StartsWith("../src-server/", StringComparison.Ordinal))
        {
            return path["../src-server/".Length..];
        }

        if (path.StartsWith("src-server/", StringComparison.Ordinal))
        {
            return path["src-server/".Length..];
        }

        if (path.StartsWith("src/", StringComparison.Ordinal))
        {
            return path["src/".Length..];
        }

        // An umbrella outside the source root can leave declarations with absolute
        // paths; reduce them to the include form used by the build.
        var serverIndex = path.LastIndexOf("/src-server/", StringComparison.Ordinal);
        if (serverIndex >= 0)
        {
            return path[(serverIndex + "/src-server/".Length)..];
        }

        var srcIndex = path.LastIndexOf("/src/", StringComparison.Ordinal);
        if (srcIndex >= 0)
        {
            return path[(srcIndex + "/src/".Length)..];
        }

        return path;
    }

    private static string CppFunctionPointer(AbiFunction function)
    {
        var returnType = AbiPlan.CppType(function.ReturnKind);
        var parameters = new List<string>();
        if (function.Kind != AbiFunctionKind.Create && !function.Static)
        {
            parameters.Add("void*");
        }

        if (function.Kind == AbiFunctionKind.EventId)
        {
            parameters.Add("const char**");
            parameters.Add("std::size_t*");
            parameters.Add("std::size_t*");
        }

        foreach (var parameter in function.Parameters)
        {
            if (parameter.IsVector || parameter.IsMap || parameter.Kind == AbiKind.Placeholder)
            {
                continue;
            }

            switch (parameter.Kind)
            {
                case AbiKind.StringView:
                    parameters.Add("const char*");
                    parameters.Add("std::size_t");
                    break;
                case AbiKind.Opaque:
                    parameters.Add("void*");
                    break;
                case AbiKind.Callback:
                    parameters.Add("void*");
                    parameters.Add("void*");
                    parameters.Add("void*");
                    break;
                default:
                    parameters.Add(AbiPlan.CppType(parameter.Kind));
                    break;
            }
        }

        foreach (var parameter in function.Parameters.Where(parameter => parameter.IsVector))
        {
            if (
                parameter.VectorElementKind == AbiKind.Opaque
                && parameter.VectorElementOwnership != ArrayElementOwnership.PairCopy
            )
            {
                // Handles are pointers to mutable objects; the array itself is read-only.
                parameters.Add("void* const*");
            }
            else
            {
                parameters.Add(
                    "const "
                        + (
                            parameter.VectorElementOwnership == ArrayElementOwnership.PairCopy
                                ? "HosihikariMapEntry"
                            : parameter.VectorElementKind == AbiKind.StringView
                                ? "HosihikariStringView"
                            : AbiPlan.CppType(parameter.VectorElementKind)
                        )
                        + "*"
                );
            }

            parameters.Add("std::size_t");
        }

        foreach (var _ in function.Parameters.Where(parameter => parameter.IsMap))
        {
            parameters.Add("HosihikariArrayView");
        }

        foreach (var parameter in function.Parameters.Where(parameter => parameter.IsOptional))
        {
            parameters.Add("bool");
        }

        if (function.NeedsPresenceFlag)
        {
            parameters.Add("bool*");
        }

        if (function.MutableStringOutRef)
        {
            parameters.Add("HosihikariStringView*");
        }

        var parameterList = parameters.Count == 0 ? "void" : string.Join(", ", parameters);
        return $"{returnType} (*{function.TableField})({parameterList})";
    }

    // The call expression has already been evaluated; this emits the return handling
    // shared by methods and namespace-level functions.
    private static IEnumerable<string> EmitCallResult(AbiFunction function, string call)
    {
        var returnType = AbiPlan.CppType(function.ReturnKind);
        var expectedVoid = function.ReturnExpected && function.ReturnKind == AbiKind.Void;
        if (function.ReturnExpected)
        {
            yield return $"    auto hs_expected = {call};";
            yield return "    if (!hs_expected)";
            yield return "    {";
            yield return $"        setLastError({ExpectedErrorText(function)});";
            yield return "        *hs_hasValue = false;";
            yield return $"        {DefaultReturn(function.ReturnKind)}";
            yield return "    }";
            yield return "    *hs_hasValue = true;";
            if (!expectedVoid)
            {
                call = "std::move(*hs_expected)";
            }
        }

        if (function.ReturnOptionalPointer)
        {
            // The call yields std::optional<T>*; a null pointer is as absent as an empty
            // optional, and the branches below expect to see the optional itself.
            yield return $"    auto hs_optionalPtr = {call};";
            yield return "    if (!hs_optionalPtr)";
            yield return "    {";
            yield return "        *hs_hasValue = false;";
            yield return $"        {DefaultReturn(function.ReturnKind)}";
            yield return "    }";
            call = "(*hs_optionalPtr)";
        }

        if (function.ReturnKind == AbiKind.Void)
        {
            if (!expectedVoid)
            {
                yield return $"    {call};";
            }
        }
        else if (function.ReturnKind == AbiKind.StringView)
        {
            yield return $"    auto result = {call};";
            // PathBuffer wraps the string without forwarding to it, so the call has to go
            // through the accessor the class does declare.
            var text = function.ReturnPathBuffer ? "result.get()" : "result";
            if (function.SpecialValue == SpecialValueKind.Path)
            {
                if (function.ReturnOptional)
                {
                    yield return "    *hs_hasValue = result.has_value();";
                    yield return "    g_stringResult.assign(result ? result->string() : \"\");";
                }
                else
                {
                    yield return "    g_stringResult.assign(result.string());";
                }

                yield return "    return HosihikariStringView{g_stringResult.data(), g_stringResult.size()};";
            }
            else if (function.ReturnOptional)
            {
                yield return "    *hs_hasValue = result.has_value();";
                yield return function.ReturnPathBuffer
                    ? "    g_stringResult.assign(result ? result->get().data() : \"\", result ? result->get().size() : 0);"
                    : "    g_stringResult.assign(result ? result->data() : \"\", result ? result->size() : 0);";
            }
            else
            {
                yield return $"    g_stringResult.assign({text}.data(), {text}.size());";
            }

            if (function.SpecialValue != SpecialValueKind.Path)
            {
                yield return "    return HosihikariStringView{g_stringResult.data(), g_stringResult.size()};";
            }
        }
        else if (function.ReturnKind == AbiKind.MapView)
        {
            yield return "    thread_local std::vector<HosihikariMapEntry> hs_mapEntries;";
            yield return "    thread_local std::vector<std::string> hs_mapStrings;";
            yield return $"    auto result = {call};";
            yield return "    hs_mapEntries.clear();";
            yield return "    hs_mapEntries.reserve(result.size());";
            yield return "    hs_mapStrings.clear();";
            yield return "    hs_mapStrings.reserve(result.size() * 2);";
            yield return "    for (auto const& item : result)";
            yield return "    {";
            yield return "        HosihikariMapEntry entry{};";
            foreach (
                var line in EmitMapEncode(
                    function.MapKeyKind,
                    ArrayElementOwnership.None,
                    null,
                    "entry.key",
                    "entry.keySize",
                    "item.first"
                )
            )
            {
                yield return "        " + line;
            }

            foreach (
                var line in EmitMapEncode(
                    function.MapValueKind,
                    function.MapValueOwnership,
                    function.MapValueNativeType,
                    "entry.value",
                    "entry.valueSize",
                    "item.second"
                )
            )
            {
                yield return "        " + line;
            }

            yield return "        hs_mapEntries.push_back(entry);";
            yield return "    }";
            yield return "    return HosihikariArrayView{hs_mapEntries.data(), hs_mapEntries.size()};";
        }
        else if (function.ReturnKind == AbiKind.ArrayView)
        {
            if (function.ArrayElementKind == AbiKind.StringView)
            {
                yield return "    thread_local std::vector<std::string> hs_arrayStrings;";
                yield return "    thread_local std::vector<HosihikariStringView> hs_arrayViews;";
                yield return $"    auto result = {call};";
                yield return "    hs_arrayStrings.clear();";
                yield return "    hs_arrayViews.clear();";
                yield return "    hs_arrayStrings.reserve(result.size());";
                yield return "    for (auto const& item : result) { hs_arrayStrings.emplace_back(item.data(), item.size()); }";
                yield return "    hs_arrayViews.reserve(hs_arrayStrings.size());";
                yield return "    for (auto const& item : hs_arrayStrings) { hs_arrayViews.push_back(HosihikariStringView{item.data(), item.size()}); }";
                yield return "    return HosihikariArrayView{hs_arrayViews.data(), hs_arrayViews.size()};";
            }
            else if (function.ArrayElementKind == AbiKind.Shared)
            {
                yield return "    thread_local std::vector<HosihikariSharedHandle> hs_arrayShared;";
                yield return $"    auto result = {call};";
                yield return "    hs_arrayShared.clear();";
                yield return "    hs_arrayShared.reserve(result.size());";
                var sharedExpression = function.ArrayElementSharedWrapper
                    is SharedWrapperKind.NotNull
                        or SharedWrapperKind.Nullable
                    ? "item.get()"
                    : "item";
                yield return $"    for (auto const& item : result) {{ hs_arrayShared.push_back(hs_make_shared_handle({sharedExpression})); }}";
                yield return "    return HosihikariArrayView{hs_arrayShared.data(), hs_arrayShared.size()};";
            }
            else
            {
                var elementType = AbiPlan.CppType(function.ArrayElementKind);
                yield return $"    thread_local std::vector<{elementType}> hs_arrayResult;";
                yield return $"    auto result = {call};";
                yield return "    hs_arrayResult.clear();";
                yield return "    hs_arrayResult.reserve(result.size());";
                if (
                    function.ArrayElementKind == AbiKind.Opaque
                    && function.ArrayElementOwnership == ArrayElementOwnership.None
                )
                {
                    yield return "    for (auto const& item : result) { hs_arrayResult.push_back(const_cast<void*>(static_cast<void const*>(item))); }";
                }
                else if (function.ArrayElementOwnership == ArrayElementOwnership.UniquePtr)
                {
                    yield return "    for (auto& item : result) { hs_arrayResult.push_back(static_cast<void*>(item.release())); }";
                }
                else if (function.ArrayElementOwnership == ArrayElementOwnership.RecordCopy)
                {
                    var recordType = function.ArrayElementNativeType ?? "void";
                    yield return $"    for (auto const& item : result) {{ hs_arrayResult.push_back(static_cast<void*>(new {recordType}(item))); }}";
                }
                else if (function.ArrayElementOwnership == ArrayElementOwnership.OptionalRecordCopy)
                {
                    var recordType = function.ArrayElementNativeType ?? "void";
                    yield return $"    for (auto const& item : result) {{ hs_arrayResult.push_back(item ? static_cast<void*>(new {recordType}(*item)) : nullptr); }}";
                }
                else if (function.ArrayElementOwnership == ArrayElementOwnership.VariantCopy)
                {
                    var variantType = function.ArrayElementNativeType ?? "void";
                    yield return $"    for (auto const& item : result) {{ hs_arrayResult.push_back(static_cast<void*>(new {variantType}(item))); }}";
                }
                else
                {
                    yield return $"    for (auto const& item : result) {{ hs_arrayResult.push_back(static_cast<{elementType}>(item)); }}";
                }

                yield return "    return HosihikariArrayView{hs_arrayResult.data(), hs_arrayResult.size()};";
            }
        }
        else if (function.ReturnKind == AbiKind.Shared)
        {
            if (function.ReturnGameRef)
            {
                // A game reference over EntityContext keeps its object in an optional-based
                // storage record, not a control block; binding the record keeps it alive.
                if (function.SharedWrapper == SharedWrapperKind.WeakPtr)
                {
                    yield return $"    auto hs_locked = ({call}).lock();";
                    yield return "    return hs_make_game_ref_handle(hs_locked);";
                }
                else
                {
                    yield return $"    auto hs_owned = {call};";
                    yield return "    return hs_make_game_ref_handle(hs_owned);";
                }
            }
            else if (function.SharedWrapper == SharedWrapperKind.WeakPtr)
            {
                yield return $"    auto hs_locked = ({call}).lock();";
                yield return "    return hs_make_shared_handle(std::move(hs_locked));";
            }
            else
            {
                var sharedExpression = function.SharedWrapper
                    is SharedWrapperKind.NotNull
                        or SharedWrapperKind.Nullable
                    ? $"({call}).get()"
                    : call;
                yield return $"    return hs_make_shared_handle({sharedExpression});";
            }
        }
        else if (
            function.SpecialValue is SpecialValueKind.TypeId or SpecialValueKind.StrongOrdering
        )
        {
            var fallback = AbiPlan.CppType(function.ReturnKind) + "{0}";
            if (function.ReturnOptional)
            {
                yield return $"    auto result = {call};";
                yield return "    *hs_hasValue = result.has_value();";
                yield return $"    return result ? {SpecialReturnExpression(function, "*result")} : {fallback};";
            }
            else
            {
                yield return $"    return {SpecialReturnExpression(function, call)};";
            }
        }
        else if (function.TimeConversion != TimeConversion.None)
        {
            if (function.ReturnOptional)
            {
                yield return $"    auto result = {call};";
                yield return "    *hs_hasValue = result.has_value();";
                yield return $"    return result ? {TimeReturnExpression(function, "*result")} : std::int64_t{{0}};";
            }
            else
            {
                yield return $"    return {TimeReturnExpression(function, call)};";
            }
        }
        else if (function.ReturnKind == AbiKind.Opaque)
        {
            if (function.ReturnOptional && function.ReturnOwned)
            {
                yield return $"    auto result = {call};";
                yield return "    *hs_hasValue = result.has_value();";
                yield return "    if (!result) { return nullptr; }";
                yield return $"    return static_cast<void*>(new {function.NativeReturnType}(std::move(*result)));";
            }
            else if (function.ReturnOptional)
            {
                // A returned optional_ref borrows an existing object; the presence flag
                // distinguishes an empty reference from a null pointer value.
                yield return $"    auto result = {call};";
                yield return "    *hs_hasValue = static_cast<bool>(result);";
                yield return "    return result ? const_cast<void*>(static_cast<void const*>(&*result)) : nullptr;";
            }
            else if (function.ReturnUniquePtr)
            {
                yield return $"    auto hs_result = {call};";
                yield return "    return static_cast<void*>(hs_result.release());";
            }
            else if (function.ReturnOwned)
            {
                yield return $"    return static_cast<void*>(new {function.NativeReturnType}({call}));";
            }
            else
            {
                var nativeReturn = function.NativeReturnType.TrimEnd();
                if (nativeReturn.EndsWith("&&", StringComparison.Ordinal))
                {
                    // An rvalue reference has no addressable object of its own; bind it
                    // to a reference first and hand out the address of what it names.
                    yield return $"    auto&& hs_reference = {call};";
                    yield return "    return const_cast<void*>(static_cast<void const*>(&hs_reference));";
                }
                else
                {
                    var address = nativeReturn.EndsWith("&", StringComparison.Ordinal)
                        ? "&" + call
                        : call;
                    yield return $"    return const_cast<void*>(static_cast<void const*>({address}));";
                }
            }
        }
        else if (function.ReturnOptional)
        {
            yield return $"    auto result = {call};";
            yield return "    *hs_hasValue = result.has_value();";
            yield return $"    return result ? static_cast<{returnType}>(*result) : {returnType}{{}};";
        }
        else if (
            function.ReturnKind == AbiKind.ISize
            && AbiPlan.IsMemberFunctionPointerType(function.NativeReturnType)
        )
        {
            // A pointer-to-member-function travels as a pointer-sized value; the cast
            // between the two is a bit-cast, not an arithmetic conversion.
            yield return $"    return std::bit_cast<{returnType}>({call});";
        }
        else
        {
            yield return $"    return static_cast<{returnType}>({call});";
        }
    }

    private static IEnumerable<string> EmitFunction(
        AbiFunction function,
        bool llAllocator,
        IrManifest manifest
    )
    {

        var returnType = AbiPlan.CppType(function.ReturnKind);
        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var callbackParameter = function.Parameters[index];
            if (callbackParameter.Kind != AbiKind.Callback)
            {
                continue;
            }

            foreach (var line in EmitCallbackSupport(function, index, callbackParameter))
            {
                yield return line;
            }

            yield return "";
        }

        var parameters = new List<string>();
        if (function.Kind != AbiFunctionKind.Create && !function.Static)
        {
            parameters.Add($"void* {SelfParameter}");
        }

        if (function.Kind == AbiFunctionKind.EventId)
        {
            parameters.Add("const char** name_data");
            parameters.Add("std::size_t* name_size");
            parameters.Add("std::size_t* id_hash");
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.IsVector || parameter.IsMap || parameter.Kind == AbiKind.Placeholder)
            {
                continue;
            }

            var name =
                function.Kind == AbiFunctionKind.Set ? "value" : CppParameterName(parameter, index);
            switch (parameter.Kind)
            {
                case AbiKind.StringView:
                    parameters.Add($"const char* {name}_data");
                    parameters.Add($"std::size_t {name}_size");
                    break;
                case AbiKind.Opaque:
                    parameters.Add($"void* {name}");
                    break;
                case AbiKind.Callback:
                    parameters.Add($"void* {name}_invoke");
                    parameters.Add($"void* {name}_userData");
                    parameters.Add($"void* {name}_release");
                    break;
                default:
                    parameters.Add($"{AbiPlan.CppType(parameter.Kind)} {name}");
                    break;
            }
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.IsVector)
            {
                var name = CppParameterName(parameter, index);
                if (
                    parameter.VectorElementKind == AbiKind.Opaque
                    && parameter.VectorElementOwnership != ArrayElementOwnership.PairCopy
                )
                {
                    parameters.Add($"void* const* {name}_data");
                }
                else
                {
                    var elementType =
                        parameter.VectorElementOwnership == ArrayElementOwnership.PairCopy
                            ? "HosihikariMapEntry"
                        : parameter.VectorElementKind == AbiKind.StringView ? "HosihikariStringView"
                        : AbiPlan.CppType(parameter.VectorElementKind);
                    parameters.Add($"const {elementType}* {name}_data");
                }

                parameters.Add($"std::size_t {name}_count");
            }
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.IsMap)
            {
                parameters.Add($"HosihikariArrayView {CppParameterName(parameter, index)}_map");
            }
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.IsOptional)
            {
                parameters.Add($"bool {CppParameterName(parameter, index)}_hasValue");
            }
        }

        if (function.NeedsPresenceFlag)
        {
            parameters.Add("bool* hs_hasValue");
        }

        if (function.CppTemplateArgument is not null)
        {
            yield return "template <class P>";
        }

        yield return $"static {returnType} {function.CppName}({string.Join(", ", parameters)}) try";
        yield return "{";
        // The error slot is thread local and sticky, so a call that succeeds must not let the
        // caller read what the previous one left behind.
        yield return "    clearLastError();";

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (!parameter.IsMap)
            {
                continue;
            }

            foreach (var line in EmitMapParameterConstruction(parameter, index))
            {
                yield return "    " + line;
            }
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (
                !parameter.IsVector
                || parameter.VectorElementOwnership != ArrayElementOwnership.PairCopy
            )
            {
                continue;
            }

            foreach (var line in EmitPairVectorConstruction(parameter, index))
            {
                yield return "    " + line;
            }
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (
                !parameter.IsReference
                || parameter.IsConst
                || parameter.IsRValueReference
                || parameter.IsMap
                // A projected opaque reference names a real object, so it binds directly.
                // The kinds whose conversion produces a temporary need the local.
                || (
                    !parameter.IsVector
                    && !parameter.IsOptional
                    && parameter.Kind != AbiKind.Shared
                    && parameter.Kind != AbiKind.StringView
                )
                || (
                    parameter.IsVector
                    && parameter.VectorElementOwnership == ArrayElementOwnership.PairCopy
                )
            )
            {
                continue;
            }

            // A non-const reference cannot bind a temporary; keep the converted value alive for the call.
            yield return $"    auto hs_arg{index} = {NativeArgumentExpression(function, parameter, index)};";
        }

        switch (function.Kind)
        {
            case AbiFunctionKind.Create:
                if (function.VariantOp == VariantOp.Create)
                {
                    foreach (var line in EmitVariantCreate(function))
                    {
                        yield return line;
                    }

                    break;
                }

                if (function.CreateViaBorrowedHolder)
                {
                    foreach (var line in EmitBorrowedCreate(function))
                    {
                        yield return line;
                    }

                    break;
                }

                if (function.TemplateCopyConstruction)
                {
                    foreach (
                        var line in EmitTemplateCopyGuard(
                            function,
                            copyAssign: false,
                            $"new {function.ClassCppName}({string.Join(", ", BuildNativeArguments(function))})",
                            "the payload of this template is not copy constructible",
                            function.TemplateCopyPayload ?? "",
                            manifest,
                            function.Surface
                        )
                    )
                    {
                        yield return line;
                    }

                    break;
                }

                yield return $"    return new {function.ClassCppName}({string.Join(", ", BuildNativeArguments(function))});";
                break;

            case AbiFunctionKind.Destroy:
                yield return function.DestroyViaBorrowedHolder
                    ? $"    hs_destroy_borrowed_or_delete<{function.ClassCppName}>({SelfParameter});"
                    : $"    delete static_cast<{function.ClassCppName}*>({SelfParameter});";
                break;

            case AbiFunctionKind.Get:
            {
                var target = FieldTarget(function);
                if (function.ReturnKind == AbiKind.StringView)
                {
                    yield return $"    auto const& value = {target};";
                    yield return "    return HosihikariStringView{value.data(), value.size()};";
                }
                else if (function.ReturnKind == AbiKind.Shared)
                {
                    if (function.ReturnGameRef)
                    {
                        yield return $"    return hs_make_game_ref_handle({target});";
                    }
                    else
                    {
                        var sharedExpression = function.SharedWrapper
                            is SharedWrapperKind.NotNull
                                or SharedWrapperKind.Nullable
                            ? $"({target}).get()"
                            : target;
                        yield return $"    return hs_make_shared_handle({sharedExpression});";
                    }
                }
                else if (function.ReturnKind == AbiKind.Opaque)
                {
                    // A pointer field is returned as-is; references, arrays, and by-value
                    // records are exposed through the address of the field.
                    var address = AbiPlan.IsPointerType(function.NativeReturnType)
                        ? target
                        : "&" + target;
                    // A volatile field cannot be cast straight to `void const*`: the qualifier
                    // has to be dropped explicitly.
                    yield return function.NativeReturnType.Contains(
                        "volatile",
                        StringComparison.Ordinal
                    )
                        ? $"    return const_cast<void*>(static_cast<void const volatile*>({address}));"
                        : $"    return const_cast<void*>(static_cast<void const*>({address}));";
                }
                else if (function.IsBitset)
                {
                    // std::bitset has no conversion operator; read its storage as the integer
                    // the member is aliased to.
                    var nativeType = AbiPlan.CppType(function.ReturnKind);
                    yield return $"    {nativeType} value;";
                    yield return $"    std::memcpy(&value, &{target}, sizeof(value));";
                    yield return "    return value;";
                }
                else
                {
                    yield return $"    return static_cast<{returnType}>({target});";
                }

                break;
            }

            case AbiFunctionKind.Set:
            {
                var target = FieldTarget(function);
                var value =
                    function.Parameters.Count == 0
                        ? "value"
                        : NativeArgument(function, function.Parameters[0], 0, "value");
                yield return $"    {target} = static_cast<{function.Parameters[0].NativeType}>({value});";
                break;
            }

            case AbiFunctionKind.Cast:
                // The cast runs against a const view and the qualified type is what a
                // downcast needs; the const is dropped once, at the return.
                if (function.CastKind != AbiCastKind.Downcast)
                {
                    yield return $"    return const_cast<{function.TargetCppName}*>(static_cast<{function.TargetCppName} const*>(static_cast<{function.ClassCppName} const*>({SelfParameter})));";
                    break;
                }

                // Endstone wraps two kinds of sender that a dynamic_cast cannot see
                // through: the public CommandSenderWrapper delegates asActor() to the
                // sender it holds, and `execute as` arrives as a core CommandOriginWrapper
                // whose asActor() is the ServerCommandSender default and answers null.
                // Ask the virtual first, then unwrap the origin's entity. The endstone
                // actor wrapper is not exported by the runtime, so instead of calling
                // getEndstoneActorPtr0 the level's own getActors() is asked to populate
                // the entity's actor component, which is the shared instance.
                if (
                    string.Equals(function.Surface, "endstone", StringComparison.Ordinal)
                    && string.Equals(
                        function.ClassCppName,
                        "endstone::CommandSender",
                        StringComparison.Ordinal
                    )
                    && string.Equals(
                        function.TargetCppName,
                        "endstone::Actor",
                        StringComparison.Ordinal
                    )
                )
                {
                    yield return "    auto const* hs_sender = static_cast<endstone::CommandSender const*>(hs_self);";
                    yield return "    if (auto* hs_actor = hs_sender->asActor()) { return hs_actor; }";
                    yield return "    if (auto const* hs_wrapper = dynamic_cast<endstone::core::CommandOriginWrapper const*>(hs_sender)) {";
                    yield return "        if (auto* hs_entity = hs_wrapper->origin_.getEntity()) {";
                    yield return "            auto& hs_component = hs_entity->entity_context_.getOrAddComponent<endstone::core::EndstoneActorComponent>();";
                    yield return "            if (!hs_component.actor) { if (auto* hs_level = ::endstone::detail::getServer().getLevel()) { (void)hs_level->getActors(); } }";
                    yield return "            return hs_component.actor.get();";
                    yield return "        }";
                    yield return "    }";
                    yield return "    return nullptr;";
                    break;
                }

                if (
                    !string.Equals(function.Surface, "levilamina", StringComparison.Ordinal)
                    || function.ClassCppName.StartsWith("ll::", StringComparison.Ordinal)
                )
                {
                    yield return $"    return const_cast<{function.TargetCppName}*>(dynamic_cast<{function.TargetCppName} const*>(static_cast<{function.ClassCppName} const*>({SelfParameter})));";
                    break;
                }

                // A dynamic_cast from a BDS class answers null at run time: the game's
                // vtables carry no usable RTTI (verified on a live player, 2026-12-03),
                // while ll's own classes have it. BDS owners downcast through the
                // carrier's component-validated tryGetFromEntity instead; a target
                // without it (or a source without getEntityContext) has no runtime check
                // available and the helper falls back to static_cast.
                // Endstone and Bedrock keep dynamic_cast: their classes do carry RTTI.
                yield return $"    return hs_levilamina_cast<{function.TargetCppName}, {function.ClassCppName}>(static_cast<{function.ClassCppName}*>({SelfParameter}));";
                break;

            case AbiFunctionKind.EventId:
            {
                // The id travels through the three out parameters, but the entry still
                // returns a pointer: the table type is shared with the casters. The managed
                // side ignores it, and without the statement the successful path would fall
                // off a non-void function.
                yield return function.EventIdUsesTypeName
                    ? $"    ll::event::EventIdView const hs_id{{ll::reflection::type_unprefix_name_v<{function.ClassCppName}>}};"
                    : $"    ll::event::EventIdView const hs_id = ll::event::getEventId<{function.ClassCppName}>;";
                yield return "    *name_data = hs_id.name.data();";
                yield return "    *name_size = hs_id.name.size();";
                yield return "    *id_hash = hs_id.hash;";
                yield return "    return nullptr;";
                break;
            }

            case AbiFunctionKind.DirectorCreate:
                foreach (var line in EmitDirectorCreate(function))
                {
                    yield return line;
                }

                break;

            case AbiFunctionKind.FreeFunction:
            {
                var call =
                    $"{function.NativeMemberName}({string.Join(", ", BuildNativeArguments(function))})";
                foreach (var line in EmitCallResult(function, call))
                {
                    yield return line;
                }

                break;
            }

            case AbiFunctionKind.Method:
            case AbiFunctionKind.StringSetter:
            {
                if (function.CallableOp == CallableOp.Invoke)
                {
                    var arguments = string.Join(", ", BuildNativeArguments(function));
                    var invocation =
                        $"(*static_cast<{function.ClassCppName}*>({SelfParameter}))({arguments})";
                    if (function.ReturnKind == AbiKind.Void)
                    {
                        yield return $"    {invocation};";
                    }
                    else
                    {
                        yield return $"    return static_cast<{AbiPlan.CppType(function.ReturnKind)}>({invocation});";
                    }

                    break;
                }

                if (function.VariantOp is VariantOp.Index or VariantOp.Get)
                {
                    foreach (var line in EmitVariantRead(function))
                    {
                        yield return line;
                    }

                    break;
                }

                var memberName = function.CallAsMemberName ?? function.NativeMemberName;
                if (
                    memberName.StartsWith("operator ", StringComparison.Ordinal)
                    && function.ReturnKind != AbiKind.Void
                    && !memberName["operator ".Length..].Contains("::", StringComparison.Ordinal)
                    && function.NativeReturnType.Contains("::", StringComparison.Ordinal)
                )
                {
                    var targetType = function.NativeReturnType.TrimEnd();
                    while (
                        targetType.EndsWith("&", StringComparison.Ordinal)
                        || targetType.EndsWith("*", StringComparison.Ordinal)
                    )
                    {
                        targetType = targetType[..^1].TrimEnd();
                    }

                    memberName = "operator " + targetType;
                }

                var target =
                    function.Static ? $"{function.ClassCppName}::{memberName}"
                    : function.RvalueQualified
                        // An &&-qualified member may only be called on an rvalue; the
                        // wrapper keeps the same object and re-borrows it for the call.
                        ? $"std::move(*{SelfCast(function)}).{memberName}"
                    : $"{SelfCast(function)}->{memberName}";
                var memberCall = function.AccessorIsCall ? target + "()" : target;
                var call = function.AccessorIsCall
                    ? function.Static
                        // A static accessor returning a const reference has nothing to assign.
                        ? $"{memberCall}.assign({string.Join(", ", BuildNativeArguments(function))})"
                        : $"{memberCall} = std::basic_string<char>({string.Join(", ", BuildNativeArguments(function))})"
                    : $"{memberCall}({string.Join(", ", BuildNativeArguments(function))})";
                if (function.BodyOverride is { } overrideBody)
                {
                    call = overrideBody.Replace("{self}", SelfCast(function), StringComparison.Ordinal);
                }
                if (function.TemplateCopyConstruction)
                {
                    foreach (
                        var line in EmitTemplateCopyGuard(
                            function,
                            copyAssign: true,
                            call,
                            "the payload of this template is not copy assignable",
                            function.TemplateCopyPayload ?? "",
                            manifest,
                            function.Surface
                        )
                    )
                    {
                        yield return line;
                    }

                    break;
                }

                foreach (var line in EmitCallResult(function, call))
                {
                    yield return line;
                }

                break;
            }
        }

        yield return "}";
        yield return "catch (std::exception const& hs_error)";
        yield return "{";
        yield return "    setLastError(hs_error.what());";
        if (function.NeedsPresenceFlag)
        {
            yield return "    if (hs_hasValue) { *hs_hasValue = false; }";
        }

        yield return "    " + DefaultReturn(function.ReturnKind);
        yield return "}";
        yield return "catch (...)";
        yield return "{";
        yield return "    setLastError(\"unknown native exception\");";
        if (function.NeedsPresenceFlag)
        {
            yield return "    if (hs_hasValue) { *hs_hasValue = false; }";
        }

        yield return "    " + DefaultReturn(function.ReturnKind);
        yield return "}";
    }

    private static IEnumerable<string> EmitVariantCreate(AbiFunction function)
    {
        var info = function.VariantInfo!;
        var alternative = function.VariantAlternative!;
        var native = info.NativeType;
        var construct = alternative.Kind switch
        {
            VariantAlternativeKind.String =>
                $"std::in_place_index<{alternative.Index}>, std::string(value_data, value_size)",
            VariantAlternativeKind.Record =>
                $"std::in_place_index<{alternative.Index}>, *static_cast<const {alternative.NativeType}*>(value)",
            _ =>
                $"std::in_place_index<{alternative.Index}>, static_cast<{alternative.NativeType}>(value)",
        };
        yield return $"    return static_cast<void*>(new {native}({construct}));";
    }

    private static IEnumerable<string> EmitBorrowedCreate(AbiFunction function)
    {
        const string holder = "hs_borrowed";
        yield return $"    auto* {holder} = new hs_borrowed_holder<{function.ClassCppName}>();";
        var callArguments = new List<string>();
        var stringOrdinal = 0;
        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.Kind == AbiKind.StringView)
            {
                var name = CppParameterName(parameter, index);
                yield return $"    {holder}->strings.emplace_back({name}_data, {name}_size);";
                callArguments.Add(BorrowedStringCallExpression(parameter, holder, stringOrdinal));
                stringOrdinal++;
            }
            else
            {
                callArguments.Add(NativeArgument(function, parameter, index));
            }
        }

        yield return $"    {holder}->value = std::make_unique<{function.ClassCppName}>({string.Join(", ", callArguments)});";
        yield return $"    auto* hs_target = {holder}->value.get();";
        yield return $"    hs_register_borrowed(hs_target, {holder}, [](void* hs_holder) {{ delete static_cast<hs_borrowed_holder<{function.ClassCppName}>*>(hs_holder); }});";
        yield return "    return hs_target;";
    }

    /// <summary>
    /// True when some projected parameter is a <c>weak_ptr&lt;ll::mod::Mod&gt;</c>. The carrier
    /// only ever hands out <c>NativeMod</c>-tagged handles for that slot, so the surface needs
    /// the tag-tolerant overload to exist at all.
    /// </summary>
    private static bool NeedsModWeakHelper(IReadOnlyList<AbiFunction> functions) =>
        functions
            .SelectMany(function => function.Parameters)
            .Any(parameter =>
                parameter.IsWeakPtr
                && string.Equals(parameter.NativePointee?.Trim(), "ll::mod::Mod", StringComparison.Ordinal)
            );

    /// <summary>
    /// The tag-tolerant weak reference for the module slot. <c>ListenerBase</c> stores a
    /// <c>weak_ptr&lt;Mod&gt;</c> while the handle a caller can offer comes from
    /// <c>NativeMod::current()</c> and carries a <c>NativeMod</c> tag; the two name the same
    /// object (single inheritance, no virtual base), so either tag is accepted.
    /// </summary>
    private static IEnumerable<string> ModWeakHelper()
    {
        yield return "[[maybe_unused]] std::weak_ptr<ll::mod::Mod> hs_weak_mod_from_handle(HosihikariSharedHandle handle)";
        yield return "{";
        yield return "    if (handle.holder == nullptr) { return {}; }";
        yield return "    if (static_cast<hs_shared_holder_base*>(handle.holder)->hs_type() == hs_type_tag<ll::mod::Mod>())";
        yield return "    {";
        yield return "        return hs_weak_from_handle<ll::mod::Mod>(handle);";
        yield return "    }";
        yield return "    return hs_weak_from_handle<ll::mod::NativeMod>(handle);";
        yield return "}";
        yield return "";
    }

    private static IEnumerable<string> EmitDirectorCreate(AbiFunction function)
    {
        var constructorCount = function.DirectorConstructorParameterCount;
        var names = function
            .Parameters.Select((parameter, index) => CppParameterName(parameter, index))
            .ToList();
        var parameterDeclarations = function
            .Parameters.Select(
                (parameter, index) => $"{AbiPlan.CppType(parameter.Kind)} {names[index]}"
            )
            .ToList();
        var baseArguments = function
            .Parameters.Take(constructorCount)
            .Select((parameter, index) => NativeArgument(function, parameter, index, names[index]))
            .ToList();
        var callbackTypes = function
            .DirectorCallbackParameters.Select(DirectorCallbackCppType)
            .ToList();
        var invokeReturnType = AbiPlan.CppType(function.DirectorReturnKind);
        var invokeType =
            $"{invokeReturnType} (*)(void*{string.Concat(callbackTypes.Select(type => ", " + type))})";
        var callbackDeclarations = function
            .DirectorCallbackParameters.Select(
                (parameter, index) =>
                    $"{parameter.DeclaredType ?? parameter.NativeType} hs_arg{index}"
            )
            .ToList();
        var callbackArguments = function
            .DirectorCallbackParameters.Select(DirectorCallbackArgument)
            .ToList();
        var invocation =
            $"hs_invoke(hs_userData{string.Concat(callbackArguments.Select(argument => ", " + argument))})";
        var methodConst = function.DirectorMethodIsConst ? " const" : "";

        yield return $"    struct hs_director final : {function.ClassCppName}";
        yield return "    {";
        yield return $"        using hs_invoke_type = {invokeType};";
        yield return "        void* hs_userData;";
        yield return "        hs_invoke_type hs_invoke;";
        yield return "        void (*hs_release)(void*);";
        yield return "";
        yield return $"        hs_director({string.Join(", ", parameterDeclarations)})";
        var initializers = new List<string>();
        if (baseArguments.Count > 0)
        {
            initializers.Add($"{function.ClassCppName}({string.Join(", ", baseArguments)})");
        }

        initializers.Add($"hs_invoke(reinterpret_cast<hs_invoke_type>({names[constructorCount]}))");
        initializers.Add($"hs_userData({names[constructorCount + 1]})");
        initializers.Add(
            $"hs_release(reinterpret_cast<void (*)(void*)>({names[constructorCount + 2]}))"
        );
        yield return "            : " + string.Join(", ", initializers);
        yield return "        {";
        yield return "        }";
        yield return "";
        yield return "        ~hs_director() override";
        yield return "        {";
        yield return "            if (hs_release) { hs_release(hs_userData); }";
        yield return "        }";
        yield return "";
        yield return $"        {function.DirectorReturnNativeType} {function.NativeMemberName}({string.Join(", ", callbackDeclarations)}){methodConst} override";
        yield return "        {";
        if (function.DirectorReturnKind == AbiKind.Void)
        {
            yield return $"            if (hs_invoke) {{ {invocation}; }}";
        }
        else
        {
            yield return "            if (!hs_invoke) { return {}; }";
            yield return $"            return static_cast<{function.DirectorReturnNativeType}>({invocation});";
        }

        yield return "        }";
        yield return "    };";
        yield return $"    return hs_make_shared_handle(std::static_pointer_cast<{function.ClassCppName}>(std::make_shared<hs_director>({string.Join(", ", names)})));";
    }

    private static string DirectorCallbackCppType(AbiParameter parameter) =>
        parameter.Kind == AbiKind.Opaque ? "void*" : AbiPlan.CppType(parameter.Kind);

    /// <summary>
    /// The declared spelling of a pointer parameter, with only the top-level reference taken
    /// off. Used where the shim casts a raw slot to the parameter type: a leading
    /// <c>const</c> on a pointer belongs to the pointee and must survive.
    /// </summary>
    private static string DeclaredPointerSpelling(AbiParameter parameter, string fallback)
    {
        var spelling = parameter.DeclaredType?.Trim();
        if (string.IsNullOrEmpty(spelling))
        {
            return fallback;
        }

        while (spelling.EndsWith("&", StringComparison.Ordinal))
        {
            spelling = spelling[..^1].TrimEnd();
        }

        if (spelling.EndsWith("* const", StringComparison.Ordinal))
        {
            spelling = spelling[..^"* const".Length] + "*";
        }

        return spelling;
    }

    private static string DirectorCallbackArgument(AbiParameter parameter, int index)
    {
        var name = $"hs_arg{index}";
        if (parameter.Kind == AbiKind.Opaque)
        {
            return parameter.IsReference
                ? $"const_cast<void*>(static_cast<void const*>(&{name}))"
                : $"const_cast<void*>(static_cast<void const*>({name}))";
        }

        return $"static_cast<{AbiPlan.CppType(parameter.Kind)}>({name})";
    }

    private static string BorrowedStringCallExpression(
        AbiParameter parameter,
        string holder,
        int ordinal
    )
    {
        if (AbiPlan.IsStringViewType(parameter.NativeType))
        {
            return $"std::string_view({holder}->strings[{ordinal}])";
        }

        if (
            AbiPlan.IsPointerType(parameter.NativeType)
            || parameter.NativeType.Contains("char*", StringComparison.Ordinal)
        )
        {
            return $"{holder}->strings[{ordinal}].c_str()";
        }

        return $"{holder}->strings[{ordinal}]";
    }

    private static IEnumerable<string> EmitVariantRead(AbiFunction function)
    {
        var info = function.VariantInfo!;
        var native = info.NativeType;
        if (function.VariantOp == VariantOp.Index)
        {
            yield return $"    return static_cast<std::int32_t>(static_cast<const {native}*>({SelfParameter})->index());";
            yield break;
        }

        var alternative = function.VariantAlternative!;
        yield return $"    auto const& hs_value = *static_cast<const {native}*>({SelfParameter});";
        if (alternative.Kind == VariantAlternativeKind.String)
        {
            yield return "    thread_local std::string hs_variantString;";
            yield return $"    if (hs_value.index() != {alternative.Index}) {{ return HosihikariStringView{{nullptr, 0}}; }}";
            yield return $"    auto const& hs_text = std::get<{alternative.Index}>(hs_value);";
            yield return "    hs_variantString.assign(hs_text.data(), hs_text.size());";
            yield return "    return HosihikariStringView{hs_variantString.data(), hs_variantString.size()};";
            yield break;
        }

        yield return $"    if (hs_value.index() != {alternative.Index}) {{ {DefaultReturn(function.ReturnKind)} }}";
        if (alternative.Kind == VariantAlternativeKind.Record)
        {
            yield return $"    return static_cast<void*>(new {alternative.NativeType}(std::get<{alternative.Index}>(hs_value)));";
        }
        else if (alternative.Kind == VariantAlternativeKind.Pointer)
        {
            yield return $"    return const_cast<void*>(static_cast<void const*>(std::get<{alternative.Index}>(hs_value)));";
        }
        else
        {
            yield return $"    return static_cast<{AbiPlan.CppType(function.ReturnKind)}>(std::get<{alternative.Index}>(hs_value));";
        }
    }

    private static bool IsSignedScalar(AbiKind kind) =>
        kind is AbiKind.I8 or AbiKind.I16 or AbiKind.I32 or AbiKind.I64 or AbiKind.ISize;

    private static IEnumerable<string> EmitMapEncode(
        AbiKind kind,
        ArrayElementOwnership ownership,
        string? nativeType,
        string target,
        string sizeTarget,
        string expression
    )
    {
        if (kind == AbiKind.StringView)
        {
            // The key and the value of an entry both take this branch inside one scope, so
            // the temporary's name derives from the target it fills.
            var stored =
                "hs_stored_"
                + (target.Contains("value", StringComparison.Ordinal) ? "Value" : "Key");
            yield return $"hs_mapStrings.emplace_back({expression}.data(), {expression}.size());";
            yield return $"auto const& {stored} = hs_mapStrings.back();";
            yield return $"{target} = reinterpret_cast<std::uint64_t>({stored}.data());";
            yield return $"{sizeTarget} = static_cast<std::uint64_t>({stored}.size());";
            yield break;
        }

        if (kind == AbiKind.Opaque && ownership != ArrayElementOwnership.None)
        {
            yield return $"{target} = reinterpret_cast<std::uint64_t>(static_cast<void*>(new {nativeType}({expression})));";
            yield break;
        }

        if (kind == AbiKind.Opaque)
        {
            yield return $"{target} = reinterpret_cast<std::uint64_t>(const_cast<void*>(static_cast<void const*>({expression})));";
            yield break;
        }

        yield return IsSignedScalar(kind)
            ? $"{target} = static_cast<std::uint64_t>(static_cast<std::int64_t>({expression}));"
            : $"{target} = static_cast<std::uint64_t>({expression});";
    }

    private static IEnumerable<string> EmitMapParameterConstruction(
        AbiParameter parameter,
        int index
    )
    {
        var name = CppParameterName(parameter, index);
        yield return $"{parameter.NativeType} hs_map{index};";
        yield return $"hs_map{index}.reserve({name}_map.size);";
        yield return $"auto const* hs_map{index}Items = static_cast<HosihikariMapEntry const*>({name}_map.data);";
        yield return $"for (std::size_t hs_map{index}Index = 0; hs_map{index}Index < {name}_map.size; ++hs_map{index}Index)";
        yield return "{";
        yield return $"    auto const& hs_entry = hs_map{index}Items[hs_map{index}Index];";
        yield return $"    hs_map{index}.emplace(";
        yield return $"        {MapEntryDecodeExpression(parameter.MapKeyKind, ArrayElementOwnership.None, parameter.MapKeyNativeType, "key", "keySize")},";
        yield return $"        {MapEntryDecodeExpression(parameter.MapValueKind, parameter.MapValueOwnership, parameter.MapValueNativeType, "value", "valueSize")});";
        yield return "}";
    }

    private static IEnumerable<string> EmitPairVectorConstruction(AbiParameter parameter, int index)
    {
        var name = CppParameterName(parameter, index);
        var pairType = $"std::pair<{parameter.VectorPairKeyType}, {parameter.VectorPairValueType}>";
        yield return $"std::vector<{pairType}> hs_vec{index};";
        yield return $"hs_vec{index}.reserve({name}_count);";
        yield return $"for (std::size_t hs_vec{index}Index = 0; hs_vec{index}Index < {name}_count; ++hs_vec{index}Index)";
        yield return "{";
        yield return $"    auto const& hs_entry = {name}_data[hs_vec{index}Index];";
        yield return $"    hs_vec{index}.emplace_back(";
        yield return $"        {MapEntryDecodeExpression(parameter.VectorPairKeyKind, ArrayElementOwnership.None, parameter.VectorPairKeyType, "key", "keySize")},";
        yield return $"        {MapEntryDecodeExpression(parameter.VectorPairValueKind, ArrayElementOwnership.None, parameter.VectorPairValueType, "value", "valueSize")});";
        yield return "}";
    }

    private static string MapEntryDecodeExpression(
        AbiKind kind,
        ArrayElementOwnership ownership,
        string? nativeType,
        string field,
        string sizeField
    )
    {
        nativeType ??= "";
        if (kind == AbiKind.StringView)
        {
            var stringType = AbiPlan.IsStringViewType(nativeType)
                ? "std::string_view"
                : "std::string";
            return $"{stringType}(reinterpret_cast<char const*>(hs_entry.{field}), hs_entry.{sizeField})";
        }

        if (kind == AbiKind.Opaque)
        {
            return ownership == ArrayElementOwnership.None
                ? $"reinterpret_cast<{nativeType}>(hs_entry.{field})"
                : $"*static_cast<{nativeType} const*>(reinterpret_cast<void const*>(hs_entry.{field}))";
        }

        if (kind == AbiKind.Bool)
        {
            return $"hs_entry.{field} != 0";
        }

        if (kind == AbiKind.F32)
        {
            return $"std::bit_cast<float>(static_cast<std::uint32_t>(hs_entry.{field}))";
        }

        if (kind == AbiKind.F64)
        {
            return $"std::bit_cast<double>(hs_entry.{field})";
        }

        var type = nativeType.Length > 0 ? nativeType : AbiPlan.CppType(kind);
        return IsSignedScalar(kind)
            ? $"static_cast<{type}>(static_cast<std::int64_t>(hs_entry.{field}))"
            : $"static_cast<{type}>(hs_entry.{field})";
    }

    private static string SpecialParameterExpression(AbiParameter parameter, string name) =>
        parameter.SpecialValue switch
        {
            SpecialValueKind.TypeId => $"Bedrock::typeid_t<{parameter.SpecialValueType}>({name})",
            SpecialValueKind.StrongOrdering =>
                $"({name} < 0 ? std::strong_ordering::less : ({name} > 0 ? std::strong_ordering::greater : std::strong_ordering::equal))",
            SpecialValueKind.Path =>
                $"std::filesystem::path(std::string({name}_data, {name}_size))",
            _ => name,
        };

    private static string SpecialReturnExpression(AbiFunction function, string expression) =>
        function.SpecialValue switch
        {
            SpecialValueKind.TypeId => $"static_cast<std::uint16_t>(({expression}).value)",
            SpecialValueKind.StrongOrdering =>
                $"static_cast<std::int8_t>(({expression}) < 0 ? -1 : (({expression}) > 0 ? 1 : 0))",
            _ => expression,
        };

    private static string TimeParameterExpression(AbiParameter parameter, string name) =>
        parameter.TimeConversion switch
        {
            TimeConversion.SystemTimePoint =>
                $"std::chrono::system_clock::time_point(std::chrono::milliseconds({name}))",
            TimeConversion.ClockTimePoint =>
                $"std::chrono::time_point<{parameter.TimeClockType}>({parameter.TimeClockType}::duration({name}))",
            TimeConversion.Duration => $"{parameter.TimeDurationType}({name})",
            _ => name,
        };

    private static string TimeReturnExpression(AbiFunction function, string expression) =>
        function.TimeConversion switch
        {
            TimeConversion.SystemTimePoint =>
                $"static_cast<std::int64_t>(std::chrono::duration_cast<std::chrono::milliseconds>(({expression}).time_since_epoch()).count())",
            TimeConversion.ClockTimePoint =>
                $"static_cast<std::int64_t>(({expression}).time_since_epoch().count())",
            TimeConversion.Duration => $"static_cast<std::int64_t>(({expression}).count())",
            _ => expression,
        };

    private static string ExpectedErrorText(AbiFunction function) =>
        AbiPlan.IsStringType(function.ExpectedErrorType ?? "")
            ? "hs_expected.error().c_str()"
            : "hs_expected.error().message().c_str()";

    private static string DefaultReturn(AbiKind kind) =>
        kind switch
        {
            AbiKind.Void => "return;",
            AbiKind.Bool => "return false;",
            AbiKind.Opaque => "return nullptr;",
            AbiKind.StringView => "return HosihikariStringView{nullptr, 0};",
            AbiKind.ArrayView => "return HosihikariArrayView{nullptr, 0};",
            AbiKind.Shared => "return HosihikariSharedHandle{nullptr, nullptr, nullptr};",
            AbiKind.MapView => "return HosihikariArrayView{nullptr, 0};",
            AbiKind.F32 => "return 0.0f;",
            AbiKind.F64 => "return 0.0;",
            _ => "return 0;",
        };

    /// <summary>
    /// The element type of a single-argument <c>std::vector&lt;T&gt;</c> or
    /// <c>std::list&lt;T&gt;</c> spelling, or null for anything else. Only the exactly known
    /// allocator-less form is unwrapped; a spelling with an allocator argument falls back to
    /// the whole type.
    /// </summary>
    private static string? ContainerElement(string spelling)
    {
        foreach (var container in (ReadOnlySpan<string>)["std::vector<", "std::list<"])
        {
            if (
                !spelling.StartsWith(container, StringComparison.Ordinal) || !spelling.EndsWith('>')
            )
            {
                continue;
            }

            var inner = spelling[container.Length..^1];
            // A second argument is an allocator or comparator; keep the element only.
            var depth = 0;
            for (var index = 0; index < inner.Length; index++)
            {
                depth += inner[index] switch
                {
                    '<' => 1,
                    '>' => -1,
                    _ => 0,
                };
                if (depth == 0 && inner[index] == ',')
                {
                    var element = inner[..index].Trim();
                    return element.Length > 0 ? element : null;
                }
            }

            return inner.Trim() is { Length: > 0 } whole ? whole : null;
        }

        return null;
    }

    /// <summary>
    /// The template arguments of a specialization spelling, or an empty list for anything
    /// else. Only top-level arguments are returned; a nested spelling stays whole inside its
    /// argument.
    /// </summary>
    private static List<string> TemplateArguments(string spelling)
    {
        var arguments = new List<string>();
        var start = spelling.IndexOf('<');
        if (start < 0 || !spelling.EndsWith('>'))
        {
            return arguments;
        }

        var depth = 0;
        // A function type inside the argument list carries its own parentheses, which nest
        // commas the same way angle brackets do.
        var parens = 0;
        var from = start + 1;
        for (var index = start; index < spelling.Length; index++)
        {
            switch (spelling[index])
            {
                case '<':
                    depth++;
                    break;
                case '>':
                    depth--;
                    break;
                case '(' when depth == 1:
                    parens++;
                    break;
                case ')' when depth == 1:
                    parens--;
                    break;
                case ',' when depth == 1 && parens == 0:
                    var argument = spelling[from..index].Trim();
                    if (argument.Length > 0)
                    {
                        arguments.Add(argument);
                    }

                    from = index + 1;
                    break;
            }
        }

        var last = spelling[from..^1].Trim();
        if (last.Length > 0)
        {
            arguments.Add(last);
        }

        return arguments;
    }

    /// <summary>
    /// One spelling and every class argument nested inside it, innermost first. A wrapper
    /// such as <c>Bedrock::UniqueOwnerPointer&lt;X&gt;</c> is only complete when <c>X</c>
    /// is, and instantiating the wrapper is itself what fails on an incomplete argument, so
    /// the leaves have to be tested before the spellings that name them.
    /// </summary>
    private static IEnumerable<string> AllArguments(string spelling)
    {
        var nested = new List<string>();
        var start = spelling.IndexOf('<');
        if (start >= 0)
        {
            foreach (var argument in TemplateArguments(spelling[start..]))
            {
                nested.AddRange(AllArguments(argument));
            }
        }

        foreach (var leaf in nested)
        {
            yield return leaf;
        }

        yield return spelling;
    }

    /// <summary>
    /// A test that is true when the argument is an incomplete type. A literal is a non-type
    /// argument and always complete, so it goes through the value form of the trait.
    /// </summary>
    private static string CompletenessTest(string argument) =>
        argument.All(character =>
            char.IsAsciiDigit(character) || character is 'U' or 'L' or 'u' or 'l'
        )
            ? $"!hs_is_complete_value_v<{argument}>"
            : $"!hs_is_complete_v<{argument}>";

    /// <summary>
    /// True when the class declares a member, or inherits a base, of a type in
    /// <see cref="UnassignablePayloads"/>. That class's implicit copy assignment assigns the
    /// member in turn, so it calls the same unexported symbol the trait claimed was there.
    /// </summary>
    /// <remarks>
    /// The carrier tree is the only place the relation is written down; neither the IR (which
    /// has no base records and drops the payload classes entirely) nor a trait reaches it. A
    /// header is found by file name, so a class whose own header is missing simply answers
    /// false — the same as today. Both members and bases are followed to any depth: a holder
    /// assigns the held class, that class assigns the next, and a break anywhere on the chain
    /// is what makes the outermost assignment fail. A payload that merely mentions a type (in
    /// a return type, say) copies nothing, so only by-value forms count.
    /// </remarks>
    private static bool StoresUnassignable(
        IrManifest manifest,
        string surface,
        string qualifiedName
    )
    {
        if (StoresCache.TryGetValue(qualifiedName, out var known))
        {
            return known;
        }

        var answer = StoresUnassignable(
            manifest,
            surface,
            qualifiedName,
            new HashSet<string>(StringComparer.Ordinal)
        );
        StoresCache.TryAdd(qualifiedName, answer);
        return answer;
    }

    /// <summary>
    /// Answers by class. The relation is a property of the class, so one answer serves every
    /// payload that reaches it, however many shims ask — without this the shared upper classes
    /// (a container, a block actor) are re-walked once per reference.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        string,
        bool
    > StoresCache = new(StringComparer.Ordinal);

    /// <summary>
    /// The frontend's <c>is_copy_assignable_v</c> answer per class, keyed by qualified name.
    /// Populated once per emit from the records; empty on IR written before 1.8, where the
    /// tables and the header walk are the whole answer.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        string,
        bool
    > CopyAssignableFacts = new(StringComparer.Ordinal);

    private static bool StoresUnassignable(
        IrManifest manifest,
        string surface,
        string qualifiedName,
        HashSet<string> visited
    )
    {
        var bare = qualifiedName.TrimStart(':');
        if (UnassignablePayloads.Contains(bare))
        {
            return true;
        }

        // `visited` is added before the walk and never removed: a class already on the way
        // down cannot reach a new leaf by being revisited, so carrying the path is not needed.
        if (!visited.Add(bare) || PayloadHeaderText(manifest, surface, bare) is not { } text)
        {
            return false;
        }

        var leaf = bare[(bare.LastIndexOf("::", StringComparison.Ordinal) + 2)..];
        // A base is inherited and a `TypedStorage<size, align, T>` member is assigned in place;
        // a pointer member copies its address and never reaches the class.
        foreach (
            var target in Regex
                .Matches(text, @"class\s+" + Regex.Escape(leaf) + @"\s*:\s*public\s+::?([\w:]+)")
                .Select(match => match.Groups[1].Value)
                .Concat(
                    Regex
                        .Matches(text, @"TypedStorage<\s*\d+\s*,\s*\d+\s*,\s*(?:::)?([\w:]+)\s*>")
                        .Select(match => match.Groups[1].Value)
                )
        )
        {
            if (StoresUnassignable(manifest, surface, target.TrimStart(':'), visited))
            {
                return true;
            }
        }

        return false;
    }

    private static string? PayloadHeaderText(
        IrManifest manifest,
        string surface,
        string qualifiedName
    )
    {
        // The payload is named as a specialization (`OwnerPtr<EntityContext>`); the header is
        // the one for the class itself.
        var bare = qualifiedName[(qualifiedName.LastIndexOf("::", StringComparison.Ordinal) + 2)..];
        var angle = bare.IndexOf('<');
        if (angle >= 0)
        {
            bare = bare[..angle];
        }

        // A nested spelling (`Bedrock::PubSub::Detail::X`) is indexed by its own name.
        var simple = bare[(bare.LastIndexOf(':') + 1)..];
        return FindHeaderByName(manifest, surface, simple) is { } header
            ? ReadHeaderText(header)
            : null;
    }

    private static string SelfCast(AbiFunction function) =>
        function.SelfConst
            ? $"static_cast<{function.ClassCppName} const*>({SelfParameter})"
            : $"static_cast<{function.ClassCppName}*>({SelfParameter})";

    /// <summary>
    /// Payloads whose copy is ill-formed however the traits report it. Each stores something
    /// incompletely copyable behind a member — a <c>vector&lt;unique_ptr&lt;forward-declared&gt;&gt;</c>
    /// or a <c>flat_map</c> of one — so the class itself answers copy-constructible and
    /// copy-assignable, and only the storage wrapper that copies it fails, one alias layer
    /// deeper than any trait reaches. Named rather than probed for that reason. Confirmed by
    /// the compiler: <c>BlockEventManager</c>'s <c>IBlockEventExecutor</c> and
    /// <c>BlockComponentStorage</c>'s <c>ComponentBase</c> are forward declarations, and
    /// <c>MolangVariableMap</c> holds the same shape.
    /// </summary>
    private static readonly HashSet<string> UncopyablePayloads = new(StringComparer.Ordinal)
    {
        "BlockEvents::BlockEventManager",
        "MolangVariableMap",
        "BlockComponentStorage",
        // Derives the above and copies its base's member.
        "NetEaseBlockComponentStorage",
    };

    /// <summary>
    /// Payloads whose copy constructor compiles but whose copy assignment does not link: the
    /// carrier declares <c>operator=</c> on the class (often <c>MCNAPI</c>, marked deprecated)
    /// without exporting it, and the storage wrapper's implicit assignment calls straight into
    /// the missing symbol. The trait reports both operations from the declaration, so this only
    /// shows up at link time. Every entry here is one <c>lld-link: undefined symbol</c> on a
    /// build of the surface.
    /// </summary>
    /// <remarks>
    /// The symbol goes missing at the first class that assigns one of these, which is not the
    /// class itself but anything holding it as a member or inheriting from it — so the test
    /// follows members and bases one class deeper (see <see cref="StoresUnassignable"/>). That
    /// is resolved from the carrier tree, since neither the IR nor a trait records it.
    /// </remarks>
    private static readonly HashSet<string> UnassignablePayloads = new(StringComparer.Ordinal)
    {
        "ActorDefinitionPtr",
        "BaseContainerMenu",
        "BaseGameVersion",
        "Bedrock::PubSub::Subscription",
        "CommandRegistry::LexicalToken",
        "Container",
        "EduSharedUriResource",
        "EntityContext",
        "ExperimentStorage",
        "FurnaceOptions",
        "GameRules",
        "InventoryTransactionManager",
        "ItemInstance",
        "LevelSettings",
        "MinecraftAccountPermissions",
        "NetworkIdentifier",
        "PlayerAuthenticationInfo",
        "PuvLoadData::LoadResultWithTiming",
        "ServerGraphicsSettings",
        "Stopwatch",
        // Each stores one of the above by value (ItemInstance, EntityContext) or derives it
        // (then copies the base), so its own implicit assignment reaches the same symbol.
        "Experiments",
        "InventoryMenu",
        "ItemGroup",
        "PlayerUIContainer",
    };

    /// <summary>
    /// Wraps a pattern-defined template copy call in a compile-time guard. The projection
    /// exists whether or not the payload supports the operation — the IR does not record
    /// copyability — so an unsupported payload answers an error at run time instead of
    /// failing the build.
    /// </summary>
    private static IEnumerable<string> EmitTemplateCopyGuard(
        AbiFunction function,
        bool copyAssign,
        string call,
        string reason,
        string payload,
        IrManifest manifest,
        string surface
    )
    {
        var probeType = string.IsNullOrWhiteSpace(payload) ? function.ClassCppName : payload;
        // A standard container only reports itself copyable: vector's copy constructor and
        // copy assignment are declared whatever the element is and only fail once
        // instantiated, which no requires-expression reaches — not even for an incomplete
        // element. So the guard judges what would have to be copied: a container payload by
        // its element, every other payload directly, and in both cases only once the
        // template arguments are complete. A unique_ptr never assigns whatever the pointee.
        var element = ContainerElement(probeType);
        var probe = element ?? probeType;
        // Neither trait reaches inside a template: every standard container and wrapper
        // declares its copy member whatever the argument is, and a carrier type that declares
        // one out of line is reported copyable even when the carrier never exports it. Where
        // the payload is such a compound (or holds a unique_ptr, which never copies) the
        // answer is not trustworthy, so the call is refused instead of risking the build —
        // and equally where the payload or any class nested inside it is one of the named ones
        // whose copy is known to fail deeper than the trait.
        // A unique_ptr never copies, and a container of them reports itself copyable anyway, so
        // the test has to look past the container to the element — checking it only where the
        // payload has no element would let `vector<unique_ptr<T>>` through. Completeness is no
        // substitute: by the time the ordering is right the element is complete and the trait
        // still answers true.
        var names = RefusalNames(probeType).ToList();
        var bare = probe.TrimStart(':');
        var refused =
            (
                copyAssign
                    ? names.Where(name =>
                        // The recorded fact decides compile-time copyability; a class the IR
                        // carries an answer for needs neither table for that. A declared
                        // operator= that never reaches the library still reports assignable,
                        // though, and only the link can tell — the unexported list is checked
                        // past the fact, not instead of it.
                        (
                            CopyAssignableFacts.TryGetValue(name, out var assignable)
                                ? !assignable
                                : UncopyablePayloads.Contains(name)
                                    || UnassignablePayloads.Contains(name)
                                    || StoresUnassignable(manifest, surface, name)
                        )
                        // A declared-but-unexported operator= is the same shape as one the
                        // trait already refuses.
                        || AbiPlan.IsUnexported(name, "operator=", surface)
                    )
                    : names.Where(name =>
                        UncopyablePayloads.Contains(name)
                        // The payload's own copy constructor can be declared without being
                        // exported; the guard cannot see that, the link can. A constructor is
                        // keyed by the class name against itself.
                        || AbiPlan.IsUnexported(name, name, surface)
                    )
            ).Any()
            || probe.Contains("unique_ptr", StringComparison.Ordinal)
            || (
                element is not null
                    ? !AbiPlan.IsFundamentalTemplateArgument(element)
                    : probe.Contains("std::optional", StringComparison.Ordinal)
                        || probe.Contains("std::vector", StringComparison.Ordinal)
                        || probe.Contains("flat_map", StringComparison.Ordinal)
            );
        // `if constexpr` is no help here: the condition does not depend on anything that is
        // still open at the call, so the untaken branch is instantiated as well — a literal
        // `true` does not shield `vector<unique_ptr<T>>::operator=` in the least. What the
        // generator can decide is therefore decided here, and only a payload whose copyability
        // the traits do report keeps a call.
        if (refused)
        {
            // A payload that compiles and only fails to link gets its own wording; the caller's
            // reason would blame an operation the class actually declares.
            var refusal =
                copyAssign
                && !UncopyablePayloads.Contains(bare)
                && UnassignablePayloads.Contains(bare)
                    ? "the carrier does not export the payload's copy assignment"
                    : reason;
            yield return $"    setLastError(\"{refusal}\");";
            yield return $"    {DefaultReturn(function.ReturnKind)}";
            yield break;
        }

        var trait = copyAssign ? "is_copy_assignable_v" : "is_copy_constructible_v";
        var unsupported = $"!::std::{trait}<P>";
        // The condition has to mention `P`, otherwise it is not dependent and the compiler
        // instantiates both branches anyway.
        var incomplete = TemplateArguments(probeType)
            .SelectMany(AllArguments)
            // A function type is always complete but has no `sizeof`.
            .Where(argument => !argument.StartsWith("void (", StringComparison.Ordinal))
            .Distinct()
            .Select(CompletenessTest)
            .ToList();
        if (element is not null)
        {
            incomplete.Add($"!hs_is_complete_v<{element}>");
        }

        // Last: `sizeof` of the payload itself needs every argument complete already.
        incomplete.Add("!hs_is_complete_v<P>");

        // A condition written with `&&` or `||` is still evaluated whole, so the trait would
        // be instantiated for an incomplete argument. Each test therefore gets its own nested
        // branch: the outer ones only ask whether an argument is complete, which a
        // requires-expression answers without instantiating anything, and the trait is only
        // reached once every argument above it has passed.
        var indent = "    ";
        foreach (var test in incomplete.Concat([unsupported]))
        {
            yield return $"{indent}if constexpr ({test})";
            yield return $"{indent}{{";
            yield return $"{indent}    setLastError(\"{reason}\");";
            yield return $"{indent}    {DefaultReturn(function.ReturnKind)}";
            yield return $"{indent}}}";
            yield return $"{indent}else";
            indent += "    ";
        }

        yield return $"{indent}{{";
        foreach (var line in EmitCallResult(function, call))
        {
            yield return indent + line;
        }

        yield return $"{indent}}}";
    }

    private static string FieldTarget(AbiFunction function)
    {
        var className = function.ClassCppName;
        var field = function.NativeMemberName;
        var call = function.AccessorIsCall ? field + "()" : field;
        return function.Static ? $"{className}::{call}" : $"{SelfCast(function)}->{call}";
    }

    private static IEnumerable<string> BuildNativeArguments(AbiFunction function)
    {
        for (var index = 0; index < function.Parameters.Count; index++)
        {
            yield return NativeArgument(function, function.Parameters[index], index);
        }
    }

    private static string NativeArgument(
        AbiFunction function,
        AbiParameter parameter,
        int index,
        string? nameOverride = null
    )
    {
        if (
            nameOverride is null
            && parameter.IsReference
            && !parameter.IsConst
            && !parameter.IsRValueReference
            && !parameter.IsMap
            && (
                parameter.IsVector
                || parameter.IsOptional
                || parameter.Kind == AbiKind.Shared
                || parameter.Kind == AbiKind.StringView
            )
            && !(
                parameter.IsVector
                && parameter.VectorElementOwnership == ArrayElementOwnership.PairCopy
            )
        )
        {
            // The hoisted local keeps the converted temporary alive so the reference binds.
            return $"hs_arg{index}";
        }

        return NativeArgumentExpression(function, parameter, index, nameOverride);
    }

    private static string NativeArgumentExpression(
        AbiFunction function,
        AbiParameter parameter,
        int index,
        string? nameOverride = null
    )
    {
        var name = nameOverride ?? CppParameterName(parameter, index);
        if (parameter.Kind == AbiKind.Placeholder)
        {
            return parameter.SpecialValue == SpecialValueKind.Nullopt ? "std::nullopt" : "nullptr";
        }

        if (parameter.IsBitset)
        {
            return $"std::bitset<{parameter.BitsetBits}>({name})";
        }

        if (
            parameter.Kind == AbiKind.ISize
            && AbiPlan.IsMemberFunctionPointerType(parameter.NativeType)
        )
        {
            return $"std::bit_cast<{parameter.NativeType}>({name})";
        }

        if (parameter.IsMap)
        {
            var mapName = $"hs_map{index}";
            return parameter.IsReference ? mapName : $"std::move({mapName})";
        }

        if (parameter.IsVector)
        {
            if (parameter.VectorElementOwnership == ArrayElementOwnership.PairCopy)
            {
                return parameter.IsReference && !parameter.IsConst
                    ? $"hs_vec{index}"
                    : $"std::move(hs_vec{index})";
            }

            if (parameter.VectorElementKind == AbiKind.StringView)
            {
                var helper = AbiPlan.IsStringViewType(parameter.VectorElementType ?? "")
                    ? "hs_make_string_view_vector"
                    : "hs_make_string_vector";
                return $"{helper}({name}_data, {name}_count)";
            }

            return parameter.VectorElementOwnership switch
            {
                ArrayElementOwnership.RecordCopy =>
                    $"hs_make_record_vector<{parameter.VectorElementNativeType}>({name}_data, {name}_count)",
                ArrayElementOwnership.OptionalRecordCopy =>
                    $"hs_make_optional_record_vector<{parameter.VectorElementNativeType}>({name}_data, {name}_count)",
                ArrayElementOwnership.VariantCopy =>
                    $"hs_make_variant_vector<{parameter.VectorElementNativeType}>({name}_data, {name}_count)",
                _ => $"hs_make_vector<{parameter.VectorElementType}>({name}_data, {name}_count)",
            };
        }

        if (parameter.IsUniquePtrParam)
        {
            var pointee = parameter.NativePointee ?? "void";
            return $"std::unique_ptr<{pointee}>(static_cast<{pointee}*>({name}))";
        }

        if (parameter.SpecialValue != SpecialValueKind.None)
        {
            if (parameter.IsOptional)
            {
                var inner = parameter.OptionalInnerType ?? parameter.NativeType;
                return $"({name}_hasValue ? std::optional<{inner}>{{{SpecialParameterExpression(parameter, name)}}} : std::nullopt)";
            }

            return SpecialParameterExpression(parameter, name);
        }

        if (parameter.IsOptionalRef)
        {
            var inner = parameter.OptionalRefInnerType ?? parameter.NativeType;
            return $"({name}_hasValue ? optional_ref<{inner}>{{static_cast<{inner}*>({name})}} : optional_ref<{inner}>{{}})";
        }

        if (parameter.IsOptional && parameter.TimeConversion != TimeConversion.None)
        {
            var inner = parameter.OptionalInnerType ?? parameter.NativeType;
            return $"({name}_hasValue ? std::optional<{inner}>{{{TimeParameterExpression(parameter, name)}}} : std::nullopt)";
        }

        if (parameter.TimeConversion != TimeConversion.None)
        {
            return TimeParameterExpression(parameter, name);
        }

        if (parameter.IsOptional)
        {
            var inner = parameter.OptionalInnerType ?? parameter.NativeType;
            if (parameter.Kind == AbiKind.StringView)
            {
                var stringType = AbiPlan.IsStringViewType(inner)
                    ? "std::basic_string_view<char>"
                    : "std::basic_string<char>";
                return $"({name}_hasValue ? std::optional<{inner}>{{{stringType}({name}_data, {name}_size)}} : std::nullopt)";
            }

            if (parameter.Kind == AbiKind.Opaque)
            {
                return $"({name}_hasValue ? std::optional<{inner}>{{*static_cast<const {inner}*>({name})}} : std::nullopt)";
            }

            return $"({name}_hasValue ? std::optional<{inner}>{{static_cast<{inner}>({name})}} : std::nullopt)";
        }

        switch (parameter.Kind)
        {
            case AbiKind.StringView:
                var stringType = AbiPlan.IsStringViewType(parameter.NativeType)
                    ? "std::basic_string_view<char>"
                    : "std::basic_string<char>";
                return $"{stringType}({name}_data, {name}_size)";

            case AbiKind.Shared:
            {
                var pointee = parameter.NativePointee ?? "void";
                if (parameter.IsGameRefParam)
                {
                    // The handle holds a copy of the storage record; bind it as it is. A
                    // weak reference is locked first, exactly as the native caller would.
                    var gameRefType = AbiPlan.StripTopLevelQualifiers(parameter.NativeType).Trim();
                    return $"hs_game_ref_from_handle<{gameRefType}>({name})";
                }

                var helper =
                    parameter.NativeType.Contains("NonOwnerPointer", StringComparison.Ordinal)
                        ? "hs_non_owner_from_handle"
                    : parameter.IsWeakPtr
                        ? string.Equals(pointee.Trim(), "ll::mod::Mod", StringComparison.Ordinal)
                            ? "hs_weak_mod_from_handle"
                            : "hs_weak_from_handle"
                    : "hs_shared_from_handle";
                // The mod overload is not a template, so it takes no pointee argument.
                return helper == "hs_weak_mod_from_handle"
                    ? $"{helper}({name})"
                    : $"{helper}<{pointee}>({name})";
            }

            case AbiKind.Opaque:
            {
                var pointee = parameter.NativePointee ?? "void";
                // `const T*` makes the pointee const; `T* const` only makes the pointer itself
                // const, which the callee's parameter does not observe.
                var declaredSpelling = (parameter.DeclaredType ?? parameter.NativeType).TrimStart();
                var constPrefix = declaredSpelling.StartsWith("const ", StringComparison.Ordinal)
                    ? "const "
                    : "";
                var core = AbiPlan.StripTopLevelQualifiers(parameter.NativeType);
                var withoutLast = core.EndsWith("*", StringComparison.Ordinal)
                    ? AbiPlan.StripTopLevelQualifiers(core[..^1].TrimEnd())
                    : core;
                if (!parameter.IsReference && withoutLast.EndsWith("*", StringComparison.Ordinal))
                {
                    // Pointer-to-pointer: the native pointee is flattened to its base type,
                    // so cast to the declared type and keep the second indirection. The
                    // declared spelling keeps a pointee's const, which StripTopLevelQualifiers
                    // would drop along with the leading qualifier.
                    return $"static_cast<{DeclaredPointerSpelling(parameter, core)}>({name})";
                }

                return parameter.IsReference
                    ? (
                        parameter.IsRValueReference
                            ? $"std::move(*static_cast<{constPrefix}{pointee}*>({name}))"
                            : $"*static_cast<{constPrefix}{pointee}*>({name})"
                    )
                    : $"static_cast<{constPrefix}{pointee}*>({name})";
            }

            case AbiKind.Callback:
                return BuildCallbackArgument(function, parameter, index, name);

            default:
                return $"static_cast<{parameter.NativeType}>({name})";
        }
    }

    private static string CallbackSuffix(AbiFunction function, int index) =>
        function.CppName + "_cb" + index.ToString(CultureInfo.InvariantCulture);

    private static string BuildCallbackArgument(
        AbiFunction function,
        AbiParameter parameter,
        int index,
        string name
    )
    {
        var suffix = CallbackSuffix(function, index);
        return parameter.Callback!.NativeType
            + "(hs_cb_closure_"
            + suffix
            + "{std::make_shared<hs_cb_state_"
            + suffix
            + ">(reinterpret_cast<hs_cb_invoke_"
            + suffix
            + ">("
            + name
            + "_invoke), "
            + name
            + "_userData, reinterpret_cast<hs_cb_release_"
            + suffix
            + ">("
            + name
            + "_release))})";
    }

    private static IEnumerable<string> EmitCallbackSupport(
        AbiFunction function,
        int index,
        AbiParameter parameter
    )
    {
        var callback = parameter.Callback!;
        var suffix = CallbackSuffix(function, index);
        var invokeReturn =
            callback.ReturnKind == AbiKind.Void ? "void" : AbiPlan.CppType(callback.ReturnKind);
        var abiParameters = new List<string> { "void* userData" };
        for (var argumentIndex = 0; argumentIndex < callback.Arguments.Count; argumentIndex++)
        {
            var argument = callback.Arguments[argumentIndex];
            switch (argument.Kind)
            {
                case AbiKind.StringView:
                    abiParameters.Add($"const char* arg{argumentIndex}_data");
                    abiParameters.Add($"std::size_t arg{argumentIndex}_size");
                    break;
                case AbiKind.Opaque:
                    abiParameters.Add($"void* arg{argumentIndex}");
                    break;
                default:
                    abiParameters.Add($"{AbiPlan.CppType(argument.Kind)} arg{argumentIndex}");
                    break;
            }
        }

        yield return $"using hs_cb_invoke_{suffix} = {invokeReturn} (*)({string.Join(", ", abiParameters)});";
        yield return $"using hs_cb_release_{suffix} = void (*)(void*);";
        yield return $"struct hs_cb_state_{suffix}";
        yield return "{";
        yield return $"    hs_cb_invoke_{suffix} invoke;";
        yield return "    void* userData;";
        yield return $"    hs_cb_release_{suffix} release;";
        yield return $"    hs_cb_state_{suffix}(hs_cb_invoke_{suffix} invoke_, void* userData_, hs_cb_release_{suffix} release_)";
        yield return "        : invoke(invoke_), userData(userData_), release(release_) {}";
        yield return $"    ~hs_cb_state_{suffix}() {{ if (release) {{ release(userData); }} }}";
        yield return "};";
        yield return $"struct hs_cb_closure_{suffix}";
        yield return "{";
        yield return $"    std::shared_ptr<hs_cb_state_{suffix}> state;";
        var nativeParameters = new List<string>();
        for (var argumentIndex = 0; argumentIndex < callback.Arguments.Count; argumentIndex++)
        {
            nativeParameters.Add(
                $"{callback.Arguments[argumentIndex].NativeType} arg{argumentIndex}"
            );
        }

        yield return $"    {callback.ReturnNativeType} operator()({string.Join(", ", nativeParameters)}) const";
        yield return "    {";
        for (var argumentIndex = 0; argumentIndex < callback.Arguments.Count; argumentIndex++)
        {
            if (callback.Arguments[argumentIndex].Kind == AbiKind.StringView)
            {
                yield return $"        HosihikariStringView hs_arg{argumentIndex}{{arg{argumentIndex}.data(), arg{argumentIndex}.size()}};";
            }
        }

        var callArguments = new List<string> { "state->userData" };
        for (var argumentIndex = 0; argumentIndex < callback.Arguments.Count; argumentIndex++)
        {
            var argument = callback.Arguments[argumentIndex];
            var argumentName = "arg" + argumentIndex.ToString(CultureInfo.InvariantCulture);
            switch (argument.Kind)
            {
                case AbiKind.StringView:
                    callArguments.Add($"hs_arg{argumentIndex}.data");
                    callArguments.Add($"hs_arg{argumentIndex}.size");
                    break;
                case AbiKind.Opaque:
                    if (argument.IsPointer)
                    {
                        callArguments.Add(
                            argument.IsConst
                                ? $"const_cast<void*>(static_cast<void const*>({argumentName}))"
                                : $"static_cast<void*>({argumentName})"
                        );
                    }
                    else
                    {
                        callArguments.Add(
                            argument.IsConst
                                ? $"const_cast<void*>(static_cast<void const*>(std::addressof({argumentName})))"
                                : $"static_cast<void*>(std::addressof({argumentName}))"
                        );
                    }

                    break;
                default:
                    callArguments.Add(
                        $"static_cast<{AbiPlan.CppType(argument.Kind)}>({argumentName})"
                    );
                    break;
            }
        }

        var invoke = $"state->invoke({string.Join(", ", callArguments)})";
        if (callback.ReturnKind == AbiKind.Void)
        {
            yield return $"        {invoke};";
        }
        else
        {
            yield return $"        return static_cast<{callback.ReturnNativeType}>({invoke});";
        }

        yield return "    }";
        yield return "};";
    }

    /// <summary>
    /// The typed C++ optional used for symbol dispatch. A user-provided copy constructor makes
    /// the native optional non-trivial, so the compiler must own the call ABI and destruction.
    /// </summary>
    private static LayoutInfo? OptionalRecordLayout(
        string? inner,
        IReadOnlyDictionary<string, LayoutInfo> layoutsByQualifiedName
    )
    {
        if (inner is null)
        {
            return null;
        }

        var name = inner
            .Replace("const ", "", StringComparison.Ordinal)
            .Replace(" const", "", StringComparison.Ordinal)
            .Trim();
        return
            layoutsByQualifiedName.TryGetValue(name, out var layout)
            || layoutsByQualifiedName.TryGetValue(AbiPlan.CompactTemplateName(name), out layout)
            ? layout
            : null;
    }

    private static string? SymbolOptionalType(
        AbiParameter parameter,
        IReadOnlyDictionary<string, LayoutInfo> layoutsByQualifiedName
    )
    {
        if (!parameter.IsOptional || parameter.IsOptionalRef)
        {
            return null;
        }

        if (parameter.IsOptionalRecord)
        {
            var layout = OptionalRecordLayout(parameter.OptionalInnerType, layoutsByQualifiedName);
            if (layout is not { Size: > 0 })
            {
                return null;
            }

            var align = layout.Align > 0 ? layout.Align : 8;
            return $"std::optional<hs_blob<{layout.Size.ToString(CultureInfo.InvariantCulture)}, {align.ToString(CultureInfo.InvariantCulture)}>>";
        }

        if (parameter.Kind == AbiKind.StringView)
        {
            var inner = AbiPlan.IsStringViewType(
                parameter.OptionalInnerType ?? parameter.NativeType
            )
                ? "std::basic_string_view<char>"
                : "std::basic_string<char>";
            return $"std::optional<{inner}>";
        }

        return AbiPlan.IsSymbolScalarKind(parameter.Kind)
            ? $"std::optional<{AbiPlan.CppType(parameter.Kind)}>"
            : null;
    }

    private static string? SymbolOptionalReturnType(
        AbiFunction function,
        IReadOnlyDictionary<string, LayoutInfo> layouts
    )
    {
        if (!function.ReturnOptional)
        {
            return null;
        }

        if (
            function.ReturnOptionalRecord
            && function.ReturnDeclarationId is not null
            && layouts.TryGetValue(function.ReturnDeclarationId, out var layout)
            && layout.Size > 0
        )
        {
            var align = layout.Align > 0 ? layout.Align : 8;
            return $"std::optional<hs_blob<{layout.Size.ToString(CultureInfo.InvariantCulture)}, {align.ToString(CultureInfo.InvariantCulture)}>>";
        }

        if (function.ReturnKind == AbiKind.StringView)
        {
            var inner = AbiPlan.IsStringViewType(function.NativeReturnType)
                ? "std::basic_string_view<char>"
                : "std::basic_string<char>";
            return $"std::optional<{inner}>";
        }

        return AbiPlan.IsSymbolScalarKind(function.ReturnKind)
            ? $"std::optional<{AbiPlan.CppType(function.ReturnKind)}>"
            : null;
    }

    private static string? SymbolOptionalArgument(AbiParameter parameter, int index)
    {
        if (!parameter.IsOptional || parameter.IsOptionalRef)
        {
            return null;
        }

        var name = CppParameterName(parameter, index);
        if (parameter.Kind == AbiKind.StringView)
        {
            var inner = AbiPlan.IsStringViewType(
                parameter.OptionalInnerType ?? parameter.NativeType
            )
                ? "std::basic_string_view<char>"
                : "std::basic_string<char>";
            return $"{inner}({name}_data, {name}_size)";
        }

        return AbiPlan.IsSymbolScalarKind(parameter.Kind)
            ? $"static_cast<{AbiPlan.CppType(parameter.Kind)}>({name})"
            : null;
    }

    private static string CppParameterName(AbiParameter parameter, int index) =>
        parameter.CppName
        ?? (
            string.IsNullOrWhiteSpace(parameter.Name)
                ? "arg" + index.ToString(CultureInfo.InvariantCulture)
                : parameter.Name
        );

    /// <summary>
    /// Standard headers the carrier's own precompiled header supplies. The shim includes
    /// carrier headers for inline bodies, and those headers assume this prelude is in place.
    /// <c>&lt;format&gt;</c> is last because its MSVC implementation needs the helpers the
    /// other headers bring in.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        (string Surface, string Name),
        string?
    > HeaderSearchCache = new();

    private static readonly string[] InlineHeaderPrelude =
    [
        "#include <algorithm>",
        "#include <array>",
        "#include <atomic>",
        "#include <bit>",
        "#include <deque>",
        "#include <functional>",
        "#include <iterator>",
        "#include <map>",
        "#include <memory>",
        "#include <optional>",
        "#include <set>",
        "#include <shared_mutex>",
        "#include <sstream>",
        "#include <string>",
        "#include <type_traits>",
        "#include <unordered_map>",
        "#include <unordered_set>",
        "#include <variant>",
        "#include <vector>",
        "#include <format>",
    ];

    /// <summary>
    /// The source file of a declaration plus the files its template arguments need. A class
    /// template spells its arguments as types, and the shim can only name the type once the
    /// argument's own header is in the translation unit.
    /// </summary>
    /// <summary>
    /// Sorts headers so a header's field-type headers come before it. A container's
    /// destructor is instantiated where the class is destroyed, so the element type has to be
    /// complete at that point; the generated headers only forward-declare it. Cycles break at
    /// the declaration order the manifest produced.
    /// </summary>
    private static List<string> OrderByFieldDependencies(
        List<string> headers,
        IrManifest manifest,
        string surface,
        IReadOnlyDictionary<string, List<DeclarationRecord>> declarationsByInclude,
        IReadOnlyDictionary<string, IReadOnlyList<MemberRecord>> membersByDeclaration,
        HashSet<string> unknownArguments
    )
    {
        var byInclude = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in headers)
        {
            var normalized = NormalizeInclude(header);
            if (!byInclude.ContainsKey(normalized))
            {
                byInclude[normalized] = header;
            }
        }

        var dependencies = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var groupedDeclarations = GroupedDeclarations(declarationsByInclude);
        foreach (var (normalized, header) in byInclude)
        {
            var list = new List<string>();
            if (declarationsByInclude.TryGetValue(normalized, out var group))
            {
                foreach (var declaration in group)
                {
                    foreach (
                        var include in FieldHeaders(
                            declaration,
                            declarationsByQualifiedName: groupedDeclarations,
                            membersByDeclaration,
                            new HashSet<string>(StringComparer.Ordinal),
                            unknownArguments
                        )
                    )
                    {
                        var dependency = NormalizeInclude(include);
                        if (dependency != normalized && byInclude.ContainsKey(dependency))
                        {
                            list.Add(dependency);
                        }
                    }
                }
            }

            dependencies[normalized] = list;
        }

        // Headers the IR never declared still carry forward declares of the types their
        // storage needs; add those edges from the files themselves.
        foreach (var (normalized, _) in byInclude)
        {
            var edges = dependencies[normalized];
            foreach (var name in ForwardDeclaredStorageTypes(manifest, surface, normalized))
            {
                if (FindHeaderByName(manifest, surface, name) is { } dependencyHeader)
                {
                    var dependency = NormalizeInclude(dependencyHeader);
                    if (dependency != normalized && byInclude.ContainsKey(dependency))
                    {
                        edges.Add(dependency);
                    }
                }
            }
        }

        // A listed header is parsed together with everything its own include list pulls in,
        // so a listed header it includes has to be treated as coming first even when the IR
        // shows no field edge between them. Without this, a header that transitively reaches
        // a forward-declaring file is ordered before the header that completes its type.
        foreach (var (normalized, _) in byInclude)
        {
            var edges = dependencies[normalized];
            foreach (var included in DirectIncludes(manifest, surface, normalized))
            {
                if (included != normalized && byInclude.ContainsKey(included))
                {
                    edges.Add(included);
                }
            }
        }

        var ordered = new List<string>();
        var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var start in byInclude.Keys)
        {
            Visit(start);
        }

        void Visit(string node)
        {
            if (!state.TryAdd(node, 1))
            {
                return;
            }

            if (dependencies.TryGetValue(node, out var nodeDependencies))
            {
                foreach (var dependency in nodeDependencies)
                {
                    Visit(dependency);
                }
            }

            state[node] = 2;
            // Emit the normalized form: the IR can hand back absolute paths, which would pin
            // the include to the tree the IR was generated from and float free of -I.
            ordered.Add(node);
        }

        return ordered;
    }

    private static IReadOnlyDictionary<string, DeclarationRecord> GroupedDeclarations(
        IReadOnlyDictionary<string, List<DeclarationRecord>> declarationsByInclude
    )
    {
        var byName = new Dictionary<string, DeclarationRecord>(StringComparer.Ordinal);
        foreach (var group in declarationsByInclude.Values)
        {
            foreach (var declaration in group)
            {
                byName.TryAdd(declaration.QualifiedName, declaration);
            }
        }

        return byName;
    }

    /// <summary>
    /// Types an include's file forward-declares and then stores by value in a container or
    /// <c>ll::TypedStorage</c>. The generated headers do not include such a type's own
    /// header, so the container's destructor sees an incomplete type.
    /// </summary>
    /// <summary>
    /// Header text by path. The dependency passes read every include once per ordering
    /// edge otherwise, which dominates the emit on a surface this size.
    /// </summary>
    private static string? ReadHeaderText(string file)
    {
        if (HeaderTextCache.TryGetValue(file, out var cached))
        {
            return cached;
        }

        string? text;
        try
        {
            text = File.ReadAllText(file);
        }
        catch (IOException)
        {
            text = null;
        }

        HeaderTextCache.TryAdd(file, text);
        return text;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        string,
        string?
    > HeaderTextCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Resolves an included path to a file, with or without the <c>src</c> root.</summary>
    /// <remarks>
    /// <see cref="NormalizeInclude"/> drops the <c>src/</c> prefix a header is spelled with, so
    /// the plain join misses every file under it. The carrier tree holds both spellings, so both
    /// have to be tried or these scans silently find nothing.
    /// </remarks>
    private static string? ResolveIncludedFile(IrManifest manifest, string surface, string include)
    {
        var relative = NormalizeInclude(include).Replace('/', Path.DirectorySeparatorChar);
        foreach (
            var pin in manifest.Sources.Where(pin =>
                string.Equals(pin.Surface, surface, StringComparison.Ordinal)
            )
        )
        {
            var direct = Path.Combine(pin.Path, relative);
            if (File.Exists(direct))
            {
                return direct;
            }

            var nested = Path.Combine(pin.Path, "src", relative);
            if (File.Exists(nested))
            {
                return nested;
            }

            // Since v26.60.13 the pin root is a side tree (src\common\common), while include
            // spellings are relative to src (common\common\...); try every ancestor named src.
            for (var ancestor = new DirectoryInfo(pin.Path); ancestor is not null; ancestor = ancestor.Parent)
            {
                if (!string.Equals(ancestor.Name, "src", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var rooted = Path.Combine(ancestor.FullName, relative);
                if (File.Exists(rooted))
                {
                    return rooted;
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> ForwardDeclaredStorageTypes(
        IrManifest manifest,
        string surface,
        string include
    )
    {
        var file = ResolveIncludedFile(manifest, surface, include);
        if (file is null)
        {
            yield break;
        }

        var text = ReadHeaderText(file);
        if (text is null)
        {
            yield break;
        }

        // The generated forward-declare lists wrap the declaration in its namespace on one line
        // — `namespace BlockEvents { class IBlockEventExecutor; }` — so anchoring at the line
        // start would miss every one of them.
        var forwardDeclared = System
            .Text.RegularExpressions.Regex.Matches(
                text,
                @"(?:^|[;{}])\s*(?:class|struct)\s+(\w+)\s*;",
                System.Text.RegularExpressions.RegexOptions.Multiline
            )
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        if (forwardDeclared.Count == 0)
        {
            yield break;
        }

        // The spellings nest — TypedStorage<8, 8, ::std::unique_ptr<::T>> — so match each
        // forward-declared name against the storage-containing lines that mention it.
        var storageLines = text.Split((char)10)
            .Where(line => StorageRegex().IsMatch(line))
            .ToList();
        foreach (var name in forwardDeclared)
        {
            var mention = new System.Text.RegularExpressions.Regex(
                @"(?<![A-Za-z0-9_])" + name + @"(?![A-Za-z0-9_])"
            );
            if (storageLines.Any(line => mention.IsMatch(line)))
            {
                yield return name;
            }
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(
        @"(?:vector|unique_ptr|optional|unordered_map|map|set|deque|TypedStorage(?:Impl)?)<"
    )]
    private static partial System.Text.RegularExpressions.Regex StorageRegex();

    /// <summary>
    /// The files an include pulls in itself. A listed header is parsed together with this
    /// set, so ordering has to respect it even where the IR records no field edge.
    /// </summary>
    private static IEnumerable<string> DirectIncludes(
        IrManifest manifest,
        string surface,
        string include
    )
    {
        var relative = NormalizeInclude(include);
        var file = ResolveIncludedFile(manifest, surface, include);
        if (file is null)
        {
            yield break;
        }

        var text = ReadHeaderText(file);
        if (text is null)
        {
            yield break;
        }

        foreach (
            System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                text,
                @"^\s*#\s*include\s+""([^""]+)""",
                System.Text.RegularExpressions.RegexOptions.Multiline
            )
        )
        {
            yield return NormalizeInclude(match.Groups[1].Value);
        }
    }

    private static IEnumerable<string> InlineBodyHeaders(
        DeclarationRecord declaration,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, IReadOnlyList<MemberRecord>> membersByDeclaration,
        HashSet<string> unknownArguments
    )
    {
        if (!string.IsNullOrWhiteSpace(declaration.Source?.File))
        {
            yield return declaration.Source!.File;
        }

        // A brstd specialization is filed under the helper that declares it, not under the
        // template itself, so the umbrella that defines the template has to be named here.
        if (declaration.QualifiedName.Contains("brstd::", StringComparison.Ordinal))
        {
            yield return "mc/platform/brstd/bitset.h";
        }

        if (declaration.Template is null)
        {
            yield break;
        }

        // A template's own header names its argument types, but the shim also stores the
        // class by value and reads its fields, so every field type of the specialization has
        // to be complete as well: std::vector<T> instantiates T's destructor, and
        // std::unique_ptr<T> deletes T. Those headers are not reachable from the arguments.
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var arguments = declaration
            .Template.Arguments.Select(argument => argument.Value)
            .SelectMany(AbiPlan.PackArgumentParts)
            .ToList();
        foreach (var argument in arguments)
        {
            foreach (
                var include in ArgumentHeaders(
                    argument,
                    declarationsByQualifiedName,
                    visited,
                    unknownArguments
                )
            )
            {
                yield return include;
            }
        }

        foreach (
            var include in FieldHeaders(
                declaration,
                declarationsByQualifiedName,
                membersByDeclaration,
                visited,
                unknownArguments
            )
        )
        {
            yield return include;
        }
    }

    /// <summary>
    /// The headers of the types the specialization declares fields of, transitively. The shim
    /// compiles the class's own inline bodies, so whether a field's type is complete decides
    /// if those bodies compile at all.
    /// </summary>
    private static IEnumerable<string> FieldHeaders(
        DeclarationRecord declaration,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, IReadOnlyList<MemberRecord>> membersByDeclaration,
        HashSet<string> visited,
        HashSet<string> unknownArguments
    )
    {
        var pending = new Queue<DeclarationRecord>();
        pending.Enqueue(declaration);
        var seenDeclarations = new HashSet<string>(StringComparer.Ordinal) { declaration.Id };
        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            if (!membersByDeclaration.TryGetValue(current.Id, out var members))
            {
                continue;
            }

            foreach (var member in members.Where(member => member.Kind == "field"))
            {
                foreach (var spelling in AbiPlan.TypeMentions(member.Type?.Canonical))
                {
                    if (!visited.Add(spelling))
                    {
                        continue;
                    }

                    if (!declarationsByQualifiedName.TryGetValue(spelling, out var dependency))
                    {
                        // The header list never declared this type, but the frontend could
                        // name it, so a header of that name exists; FindHeaderByName decides.
                        var unqualified = spelling[(spelling.LastIndexOf(':') + 1)..];
                        if (unqualified.Length > 0)
                        {
                            unknownArguments.Add(unqualified);
                        }

                        continue;
                    }

                    if (seenDeclarations.Add(dependency.Id))
                    {
                        // Follow every field type, not only template ones: the field is
                        // stored inline, so its own fields have to be complete too.
                        pending.Enqueue(dependency);
                    }

                    if (!string.IsNullOrWhiteSpace(dependency.Source?.File))
                    {
                        yield return dependency.Source!.File;
                    }
                }
            }
        }
    }

    private static IEnumerable<string> ArgumentHeaders(
        string value,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        HashSet<string> visited,
        HashSet<string> unknownArguments
    )
    {
        var type = AbiPlan.NormalizeTemplateTypeName(value);
        if (
            string.IsNullOrWhiteSpace(type)
            || AbiPlan.IsFundamentalTemplateArgument(type)
            || AbiPlan.IsLiteralTemplateArgument(type)
            || !visited.Add(type)
        )
        {
            yield break;
        }

        if (type.Contains("brstd::", StringComparison.Ordinal))
        {
            yield return "mc/platform/brstd/bitset.h";
        }

        // An argument the header list never declared (a component flag, a nested helper) still
        // has a header named after its unqualified spelling; the frontend could resolve the
        // type, so the header exists even where the IR does not record it.
        var unqualified = type[(type.LastIndexOf(':') + 1)..];
        if (
            unqualified.Length > 0
            && !declarationsByQualifiedName.ContainsKey(type)
            && !declarationsByQualifiedName.Values.Any(declaration =>
                string.Equals(declaration.QualifiedName, unqualified, StringComparison.Ordinal)
            )
        )
        {
            unknownArguments.Add(unqualified);
        }

        if (declarationsByQualifiedName.TryGetValue(type, out var declaration))
        {
            if (!string.IsNullOrWhiteSpace(declaration.Source?.File))
            {
                yield return declaration.Source!.File;
            }

            if (declaration.Template is not null)
            {
                foreach (
                    var nested in declaration
                        .Template.Arguments.Select(argument => argument.Value)
                        .SelectMany(AbiPlan.PackArgumentParts)
                )
                {
                    foreach (
                        var include in ArgumentHeaders(
                            nested,
                            declarationsByQualifiedName,
                            visited,
                            unknownArguments
                        )
                    )
                    {
                        yield return include;
                    }
                }
            }

            yield break;
        }

        var open = type.IndexOf('<');
        if (open <= 0)
        {
            yield break;
        }

        var name = type[..open];
        var close = type.LastIndexOf('>');
        var inner = close > open ? type[(open + 1)..close] : "";
        foreach (var part in AbiPlan.SplitTemplateArguments(inner))
        {
            foreach (
                var include in ArgumentHeaders(
                    part,
                    declarationsByQualifiedName,
                    visited,
                    unknownArguments
                )
            )
            {
                yield return include;
            }
        }
    }

    /// <summary>
    /// Finds the header of a type the IR never declared by looking for a file named after it
    /// under the manifest's source roots. The frontend resolved the type, so the file exists;
    /// a name that matches zero or several files is skipped.
    /// </summary>
    private static string? FindHeaderByName(IrManifest manifest, string surface, string name)
    {
        if (HeaderSearchCache.TryGetValue((surface, name), out var cached))
        {
            return cached;
        }

        // Enumerating all three source trees per name is the difference between seconds and
        // minutes on a full header set, so the trees are indexed once and reused.
        var index = HeaderIndexFor(manifest, surface);
        string? found = null;
        var matches = index.TryGetValue(name, out var known) ? known : [];
        if (
            Environment.GetEnvironmentVariable("HS_DUMP_HEADERS") is not null
            && matches.Count != 1
        )
        {
            Console.Error.WriteLine(
                $"header index: {name} matches={matches.Count} [{string.Join(", ", matches.Take(4))}]"
            );
        }
        if (matches.Count == 1)
        {
            found = matches[0];
        }
        else if (matches.Count > 1)
        {
            // A built carrier keeps a staged copy of every header under build\.gens; the
            // source trees win. A per-side carrier may also carry untracked flat mirrors,
            // which lose to the side roots.
            static int Rank(string path) =>
                path.Contains("\\src\\common\\common\\", StringComparison.OrdinalIgnoreCase)
                || path.Contains("\\src\\server\\common\\", StringComparison.OrdinalIgnoreCase)
                    ? 0
                    : path.Contains("\\src\\", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
            var best = matches.Min(Rank);
            var winners = matches.Where(match => Rank(match) == best).ToList();
            if (winners.Count == 1)
            {
                found = winners[0];
            }
        }

        HeaderSearchCache[(surface, name)] = found;
        return found;
    }

    private static Dictionary<string, List<string>> HeaderIndexFor(
        IrManifest manifest,
        string surface
    )
    {
        if (HeaderIndexCache.TryGetValue(surface, out var cached))
        {
            return cached;
        }

        var index = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        // The symbol IR pins only the shared source root; the server-only headers live in a
        // sibling tree, so it is searched as well.
        var roots = manifest
            .Sources.Where(pin => string.Equals(pin.Surface, surface, StringComparison.Ordinal))
            .Select(pin => pin.Path)
            .SelectMany(root =>
                new[]
                {
                    root,
                    Path.GetFullPath(
                        Path.Combine(root.TrimEnd((char)47, (char)92), "..", "src-server")
                    ),
                    // v26.60.13: the pin root is src\common\common and the server tree is
                    // <src>\server\common.
                    Path.GetFullPath(
                        Path.Combine(root.TrimEnd((char)47, (char)92), "..", "..", "server", "common")
                    ),
                }
            )
            .Select(root => root.Trim());
        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(root, "*.h", SearchOption.AllDirectories))
            {
                // A per-side tree can carry untracked src\ll and src\mc mirrors of the side
                // roots; indexing both spellings makes every name ambiguous (two matches),
                // so the flat copies lose to the side trees.
                var relative = Path.GetRelativePath(root, file);
                if (
                    Directory.Exists(Path.Combine(root, "src", "common", "common"))
                    && (
                        relative.StartsWith("src" + Path.DirectorySeparatorChar + "ll", StringComparison.OrdinalIgnoreCase)
                        || relative.StartsWith("src" + Path.DirectorySeparatorChar + "mc", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    continue;
                }

                var key = Path.GetFileNameWithoutExtension(file);
                if (!index.TryGetValue(key, out var list))
                {
                    index[key] = list = [];
                }

                list.Add(file);
            }
        }

        HeaderIndexCache[surface] = index;
        return index;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        string,
        Dictionary<string, List<string>>
    > HeaderIndexCache = new(StringComparer.Ordinal);

    private static void WriteSymbolSurface(
        string directory,
        List<string> header,
        string manifestHash,
        IrConfiguration configuration,
        string surface,
        IReadOnlyList<AbiFunction> functions,
        IReadOnlyList<IrRecord> records,
        string targetModule,
        IrManifest manifest,
        bool resolveByName = false
    )
    {
        var members = records
            .OfType<MemberRecord>()
            .Where(member =>
                string.Equals(member.Configuration, configuration.Id, StringComparison.Ordinal)
            )
            .GroupBy(member => member.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var layouts = records
            .OfType<VariantRecord>()
            .Where(variant =>
                string.Equals(variant.Configuration, configuration.Id, StringComparison.Ordinal)
            )
            .Where(variant => variant.Layout is not null)
            .GroupBy(variant => variant.DeclarationId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.First().Layout!,
                StringComparer.Ordinal
            );

        var source = new List<string>
        {
            "// <auto-generated/>",
            $"// ir-manifest-sha256: {manifestHash}",
            "#include \"binding_table.h\"",
            "",
            "#include <cstddef>",
            "#include <cstdint>",
            "#include <cstring>",
            "#include <exception>",
            "#include <memory>",
            "#include <mutex>",
            "#include <new>",
            "#include <optional>",
            "#include <stdexcept>",
            "#include <string>",
            "#include <string_view>",
            "#include <typeindex>",
            "#include <unordered_map>",
            "#include <utility>",
            "#include <vector>",
            "#ifdef _WIN32",
            "#ifndef NOMINMAX",
            "#define NOMINMAX",
            "#endif",
            "#include <windows.h>",
            "#else",
            "#include <dlfcn.h>",
            "#include <link.h>",
            "#endif",
            "",
        };

        var declarationsByQualifiedName = records
            .OfType<DeclarationRecord>()
            .GroupBy(declaration => declaration.QualifiedName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        // Members whose body is an inline definition are called directly. A template
        // instance never gets a game symbol, so its inline bodies are the only route to
        // those members; the headers are included for exactly that.
        var unknownArguments = new HashSet<string>(StringComparer.Ordinal);
        // Inline bodies are compiled for exactly the declarations that carry one; the
        // members tell FieldHeaders which field types the class stores by value.
        var inlineBodyMembers = records
            .OfType<MemberRecord>()
            .Where(member =>
                string.Equals(member.Configuration, configuration.Id, StringComparison.Ordinal)
            )
            .GroupBy(member => member.DeclarationId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<MemberRecord>)group.ToList(),
                StringComparer.Ordinal
            );
        var inlineHeaders = records
            .OfType<DeclarationRecord>()
            .Where(declaration =>
                string.Equals(declaration.Surface, surface, StringComparison.Ordinal)
            )
            .Where(declaration =>
                functions.Any(function =>
                    function.InlineBody
                    && string.Equals(
                        function.DeclarationId,
                        declaration.Id,
                        StringComparison.Ordinal
                    )
                )
            )
            .SelectMany(declaration =>
                InlineBodyHeaders(
                    declaration,
                    declarationsByQualifiedName,
                    inlineBodyMembers,
                    unknownArguments
                )
            )
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        // A header can name types whose own headers it does not include (the carrier
        // generated them independently), and a class reached only as a template argument can
        // still store an incomplete type. Close the set over field types until it stops
        // growing, so every class the shim instantiates or deletes is complete.
        // A header commonly declares several records; every one of them contributes.
        var declarationsByInclude = new Dictionary<string, List<DeclarationRecord>>(
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var declaration in records.OfType<DeclarationRecord>())
        {
            if (string.IsNullOrWhiteSpace(declaration.Source?.File))
            {
                continue;
            }

            var key = NormalizeInclude(declaration.Source!.File);
            if (!declarationsByInclude.TryGetValue(key, out var group))
            {
                declarationsByInclude[key] = group = [];
            }

            group.Add(declaration);
        }

        var expanded = new HashSet<string>(
            inlineHeaders.Select(NormalizeInclude),
            StringComparer.OrdinalIgnoreCase
        );
        for (var pass = 0; pass < 64; pass++)
        {
            var additions = new List<string>();
            foreach (var expandedHeader in expanded.ToList())
            {
                if (!declarationsByInclude.TryGetValue(expandedHeader, out var group))
                {
                    continue;
                }

                foreach (var declaration in group)
                {
                    foreach (
                        var include in FieldHeaders(
                            declaration,
                            declarationsByQualifiedName,
                            inlineBodyMembers,
                            new HashSet<string>(StringComparer.Ordinal),
                            unknownArguments
                        )
                    )
                    {
                        if (expanded.Add(NormalizeInclude(include)))
                        {
                            additions.Add(include);
                        }
                    }
                }
            }

            if (additions.Count == 0)
            {
                break;
            }

            inlineHeaders.AddRange(additions);
        }
        // A class the IR never declared can still be an inline-body dependency (a base
        // header pulled in by another one). Its own forward declares name the types its
        // storage needs; read them from the file rather than the records. A header found
        // this way can forward-declare further types, so repeat until the set is stable.
        var scanned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var pass = 0; pass < 16; pass++)
        {
            var before = inlineHeaders.Count;
            foreach (var listedHeader in inlineHeaders.ToList())
            {
                if (!scanned.Add(NormalizeInclude(listedHeader)))
                {
                    continue;
                }

                if (Environment.GetEnvironmentVariable("HS_DUMP_HEADERS") is not null)
                {
                    Console.Error.WriteLine($"scan header: {listedHeader}");
                }

                foreach (
                    var unknown in ForwardDeclaredStorageTypes(manifest, surface, listedHeader)
                )
                {
                    if (Environment.GetEnvironmentVariable("HS_DUMP_HEADERS") is not null)
                    {
                        Console.Error.WriteLine(
                            $"forward-declared storage type {unknown} in {listedHeader}"
                        );
                    }

                    unknownArguments.Add(unknown);
                }
            }

            foreach (var unknown in unknownArguments)
            {
                if (FindHeaderByName(manifest, surface, unknown) is { } unknownHeader)
                {
                    inlineHeaders.Add(unknownHeader);
                }
            }

            inlineHeaders = inlineHeaders.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (inlineHeaders.Count == before)
            {
                break;
            }
        }

        inlineHeaders = inlineHeaders
            .Select(NormalizeInclude)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // The generated headers forward-declare types whose by-value storage they use
        // (std::vector<T>, std::unique_ptr<T>, ll::TypedStorage<...>), so the include order
        // decides whether T is complete where the container instantiates its destructor.
        // Order the set so every field type's own header precedes its user.
        inlineHeaders = OrderByFieldDependencies(
            inlineHeaders,
            manifest,
            surface,
            declarationsByInclude,
            inlineBodyMembers,
            unknownArguments
        );

        // The same completions the other writer hoists, pinned ahead of the ordered set: a
        // type that only a carrier header forward-declares can be poisoned before the field
        // order ever reaches its definition, and the field order alone cannot rank it.
        inlineHeaders = HoistCompletionHeaders(inlineHeaders, manifest, surface)
            .Select(spelling => ResolveHoistedInclude(manifest, surface, spelling))
            .Concat(inlineHeaders)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (inlineHeaders.Count > 0)
        {
            // The game headers lean on the carrier's precompiled header and assume the
            // standard library is already in place, so supply what they use. <format> goes
            // last: its MSVC implementation needs the helpers the other headers bring.
            source.Add("#include <fmt/format.h>");
            source.Add("#include <fmt/args.h>");
            foreach (var prelude in InlineHeaderPrelude)
            {
                source.Add(prelude);
            }

            var sourceRoots = manifest
                .Sources.Where(pin => string.Equals(pin.Surface, surface, StringComparison.Ordinal))
                .Select(pin => pin.Path.Replace('\\', '/').TrimEnd('/'))
                .Where(root => root.Length > 0)
                .OrderByDescending(root => root.Length)
                .ToList();
            foreach (var inlineHeader in inlineHeaders)
            {
                // The pin path is absolute; strip it so the emitted include is stable across
                // checkouts and matches the include directories the shim build passes.
                var normalized = inlineHeader.Replace('\\', '/');
                var root = sourceRoots.FirstOrDefault(candidate =>
                    normalized.StartsWith(candidate + "/", StringComparison.OrdinalIgnoreCase)
                );
                var includePath = root is null ? normalized : normalized[(root.Length + 1)..];
                source.Add($"#include \"{includePath}\"");
            }
        }

        AddIncompleteCarrierTypes(source, surface);
        source.Add("");
        source.Add("namespace {");
        source.Add("");
        // Inline-body functions are emitted by the link-carrier builder, so the names it
        // relies on have to exist here too.
        source.Add("using hosihikari::abi::setLastError;");
        source.Add("using hosihikari::abi::clearLastError;");
        source.Add("thread_local std::string g_stringResult;");
        source.Add("thread_local std::string g_stringOutResult;");
        source.Add("");
        source.Add("// Reports a rewritten string argument back through the caller's view; the");
        source.Add("// destructor runs on every return path.");
        source.Add("struct hs_string_out_guard");
        source.Add("{");
        source.Add("    std::string& value;");
        source.Add("    HosihikariStringView* out;");
        source.Add("    ~hs_string_out_guard()");
        source.Add("    {");
        source.Add("        if (out != nullptr)");
        source.Add("        {");
        source.Add("            g_stringOutResult.assign(value);");
        source.Add(
            "            *out = HosihikariStringView{g_stringOutResult.data(), g_stringOutResult.size()};"
        );
        source.Add("        }");
        source.Add("    }");
        source.Add("};");
        source.Add("");
        source.Add("// Keeps the strings a borrowed-string class refers to alive until the object");
        source.Add("// is destroyed; the registry is keyed by the object pointer.");
        source.Add("struct hs_symbol_holder");
        source.Add("{");
        source.Add("    std::vector<std::string> strings;");
        source.Add("};");
        source.Add("");
        source.Add("inline std::mutex hs_symbolHolderMutex;");
        source.Add("inline std::unordered_map<void*, hs_symbol_holder*> hs_symbolHolders;");
        source.Add("");
        source.Add("inline void hs_register_symbol_holder(void* target, hs_symbol_holder* holder)");
        source.Add("{");
        source.Add("    std::lock_guard<std::mutex> lock(hs_symbolHolderMutex);");
        source.Add("    hs_symbolHolders[target] = holder;");
        source.Add("}");
        source.Add("");
        source.Add("inline void hs_release_symbol_holder(void* target)");
        source.Add("{");
        source.Add("    hs_symbol_holder* holder = nullptr;");
        source.Add("    {");
        source.Add("        std::lock_guard<std::mutex> lock(hs_symbolHolderMutex);");
        source.Add("        auto it = hs_symbolHolders.find(target);");
        source.Add("        if (it != hs_symbolHolders.end())");
        source.Add("        {");
        source.Add("            holder = it->second;");
        source.Add("            hs_symbolHolders.erase(it);");
        source.Add("        }");
        source.Add("    }");
        source.Add("    delete holder;");
        source.Add("}");
        source.Add("");

        AppendSymbolResolution(source, configuration.Os, targetModule, resolveByName);

        source.Add("");
        // A std::initializer_list and a buffer_span are both {begin, end}; the shim builds
        // one over the caller's buffer and passes it by value. A gsl::span stores its size
        // before the pointer (storage_type derives from the extent), so it needs its own
        // struct rather than the array view.
        source.Add("struct HosihikariSpanView");
        source.Add("{");
        source.Add("    std::size_t size;");
        source.Add("    void const* data;");
        source.Add("};");
        source.Add("");
        source.Add("struct HosihikariInitListView");
        source.Add("{");
        source.Add("    void const* begin;");
        source.Add("    void const* end;");
        source.Add("};");
        source.Add("");
        source.Add("inline void* hs_allocate(std::size_t size, std::size_t align)");
        source.Add("{");
        source.Add("    return align > 16");
        source.Add("        ? ::operator new(size, std::align_val_t(align))");
        source.Add("        : ::operator new(size);");
        source.Add("}");
        source.Add("inline void hs_deallocate(void* pointer, std::size_t align) noexcept");
        source.Add("{");
        source.Add("    if (pointer == nullptr) { return; }");
        source.Add("    if (align > 16) { ::operator delete(pointer, std::align_val_t(align)); }");
        source.Add("    else { ::operator delete(pointer); }");
        source.Add("}");
        source.Add("");
        // The shim hands a heap allocation to the caller by returning its pointer; a throw
        // between the allocation and the hand-off would otherwise leak it. Unwinding runs
        // the destructor, so the pointer is given back on every exceptional exit.
        source.Add("struct hs_owned_allocation");
        source.Add("{");
        source.Add("    void* pointer;");
        source.Add("    std::size_t align;");
        source.Add("    hs_owned_allocation(std::size_t size, std::size_t alignment)");
        source.Add("        : pointer(hs_allocate(size, alignment)), align(alignment) { }");
        source.Add("    hs_owned_allocation(hs_owned_allocation const&) = delete;");
        source.Add("    hs_owned_allocation& operator=(hs_owned_allocation const&) = delete;");
        source.Add("    ~hs_owned_allocation() { hs_deallocate(pointer, align); }");
        source.Add("    void* release() noexcept");
        source.Add("    {");
        source.Add("        void* const released = pointer;");
        source.Add("        pointer = nullptr;");
        source.Add("        return released;");
        source.Add("    }");
        source.Add("};");
        source.Add("");
        // The callee constructs a non-trivial result in the shim's raw storage; the scope
        // destroys it on every exit, including the ones that skip the explicit hand-off.
        source.Add("template <typename T>");
        source.Add("struct hs_typed_scope");
        source.Add("{");
        source.Add("    unsigned char* storage;");
        source.Add("    ~hs_typed_scope() { reinterpret_cast<T*>(storage)->~T(); }");
        source.Add("};");

        var stringDestructor = StringDestructor(manifest, configuration);
        if (stringDestructor is not null)
        {
            source.Add("");
            source.Add("inline void hs_destroy_string(std::basic_string<char> const* value)");
            source.Add("{");
            source.Add("    using HsDestroy = void (*)(std::basic_string<char>*);");
            source.Add(
                $"    static HsDestroy const destroy = reinterpret_cast<HsDestroy>(hs_resolve({stringDestructor.Value.Offset}, {CppLiteral(stringDestructor.Value.Symbol)}));"
            );
            source.Add("    auto* mutableValue = const_cast<std::basic_string<char>*>(value);");
            source.Add(
                "    if (destroy != nullptr) { destroy(mutableValue); } else { mutableValue->~basic_string(); }"
            );
            source.Add("}");
            source.Add("");
            source.Add("struct hs_string_scope");
            source.Add("{");
            source.Add("    std::basic_string<char> const* value;");
            source.Add("    ~hs_string_scope() { hs_destroy_string(value); }");
            source.Add("};");
        }

        source.Add("");
        source.Add("template <class T, class U>");
        source.Add(
            "[[maybe_unused]] std::vector<T> hs_make_vector(U const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<T> result;");
        source.Add("    result.reserve(count);");
        source.Add(
            "    for (std::size_t i = 0; i < count; ++i) { result.push_back(static_cast<T>(data[i])); }"
        );
        source.Add("    return result;");
        source.Add("}");
        source.Add(
            "[[maybe_unused]] inline std::vector<std::basic_string<char>> hs_make_string_vector(HosihikariStringView const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<std::basic_string<char>> result;");
        source.Add("    result.reserve(count);");
        source.Add(
            "    for (std::size_t i = 0; i < count; ++i) { result.emplace_back(data[i].data, data[i].size); }"
        );
        source.Add("    return result;");
        source.Add("}");
        source.Add(
            "[[maybe_unused]] inline std::vector<std::basic_string_view<char>> hs_make_string_view_vector(HosihikariStringView const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<std::basic_string_view<char>> result;");
        source.Add("    result.reserve(count);");
        source.Add(
            "    for (std::size_t i = 0; i < count; ++i) { result.emplace_back(data[i].data, data[i].size); }"
        );
        source.Add("    return result;");
        source.Add("}");
        source.Add("template <std::size_t Size, std::size_t Align>");
        source.Add("struct hs_blob");
        source.Add("{");
        source.Add("    alignas(Align) unsigned char data[Size];");
        source.Add("};");
        source.Add("template <std::size_t Size, std::size_t Align>");
        source.Add(
            "[[maybe_unused]] std::vector<hs_blob<Size, Align>> hs_make_blob_vector(void* const* data, std::size_t count)"
        );
        source.Add("{");
        source.Add("    std::vector<hs_blob<Size, Align>> result;");
        source.Add("    result.reserve(count);");
        source.Add("    for (std::size_t i = 0; i < count; ++i)");
        source.Add("    {");
        source.Add("        hs_blob<Size, Align> blob{};");
        source.Add("        if (data[i] != nullptr) { std::memcpy(blob.data, data[i], Size); }");
        source.Add("        result.push_back(blob);");
        source.Add("    }");
        source.Add("    return result;");
        source.Add("}");
        source.Add("struct hs_unique_void_deleter");
        source.Add("{");
        source.Add("    void operator()(void*) const noexcept {}");
        source.Add("};");
        source.Add("template <class T>");
        source.Add("[[maybe_unused]] void const* hs_type_tag()");
        source.Add("{");
        source.Add("    static const int tag = 0;");
        source.Add("    return &tag;");
        source.Add("}");
        source.Add("struct hs_shared_holder_base");
        source.Add("{");
        source.Add("    virtual ~hs_shared_holder_base() = default;");
        source.Add("    virtual std::shared_ptr<const void> hs_share() const = 0;");
        source.Add("    virtual void const* hs_type() const = 0;");
        source.Add("};");
        source.Add("");
        source.Add("template <class T>");
        source.Add("struct hs_shared_holder final : hs_shared_holder_base");
        source.Add("{");
        source.Add(
            "    explicit hs_shared_holder(std::shared_ptr<T> value) : value(std::move(value)) {}"
        );
        source.Add("    std::shared_ptr<T> value;");
        source.Add("    std::shared_ptr<const void> hs_share() const override");
        source.Add("    {");
        source.Add("        return std::shared_ptr<const void>(value, value.get());");
        source.Add("    }");
        source.Add("");
        source.Add("    void const* hs_type() const override { return hs_type_tag<T>(); }");
        source.Add("};");
        source.Add("");
        source.Add("template <class T>");
        source.Add("[[maybe_unused]] void hs_release_shared_holder(void* holder)");
        source.Add("{");
        source.Add("    delete static_cast<hs_shared_holder<T>*>(holder);");
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] HosihikariSharedHandle hs_make_shared_handle(std::shared_ptr<T> value)"
        );
        source.Add("{");
        source.Add("    if (!value) { return HosihikariSharedHandle{nullptr, nullptr, nullptr}; }");
        source.Add("    auto* holder = new hs_shared_holder<T>(std::move(value));");
        source.Add(
            "    return HosihikariSharedHandle{holder, const_cast<void*>(static_cast<void const*>(holder->value.get())), &hs_release_shared_holder<T>};"
        );
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] HosihikariSharedHandle hs_make_non_owner_handle(std::shared_ptr<T> value)"
        );
        source.Add("{");
        source.Add("    if (!value) { return HosihikariSharedHandle{nullptr, nullptr, nullptr}; }");
        source.Add("    void* target = *reinterpret_cast<void**>(value.get());");
        source.Add("    auto* holder = new hs_shared_holder<T>(std::move(value));");
        source.Add(
            "    return HosihikariSharedHandle{holder, target, &hs_release_shared_holder<T>};"
        );
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] std::shared_ptr<T> hs_shared_from_handle(HosihikariSharedHandle handle)"
        );
        source.Add("{");
        source.Add("    if (handle.holder == nullptr) { return {}; }");
        source.Add("    auto* holder = static_cast<hs_shared_holder_base*>(handle.holder);");
        source.Add("    if (holder->hs_type() != hs_type_tag<T>())");
        source.Add("    {");
        source.Add("        throw std::invalid_argument(\"shared handle type mismatch\");");
        source.Add("    }");
        source.Add("    using Value = std::remove_const_t<T>;");
        source.Add("    auto shared = holder->hs_share();");
        source.Add("    auto* raw = const_cast<Value*>(static_cast<Value const*>(shared.get()));");
        source.Add("    return std::shared_ptr<T>(std::move(shared), raw);");
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] std::weak_ptr<T> hs_weak_from_handle(HosihikariSharedHandle handle)"
        );
        source.Add("{");
        source.Add("    return std::weak_ptr<T>(hs_shared_from_handle<T>(handle));");
        source.Add("}");
        source.Add("");

        // Conditional here too: a symbol surface can be built from a fixture with no Carrier
        // headers at all, where `ll::mod::Mod` does not name anything.
        if (NeedsModWeakHelper(functions))
        {
            foreach (var line in ModWeakHelper())
            {
                source.Add(line);
            }
        }

        source.Add("template <class T>");
        source.Add("[[maybe_unused]] void hs_release_game_ref_handle(void* holder)");
        source.Add("{");
        source.Add("    delete static_cast<T*>(holder);");
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] HosihikariSharedHandle hs_make_game_ref_handle(T const& value)"
        );
        source.Add("{");
        source.Add(
            "    if (!static_cast<bool>(value)) { return HosihikariSharedHandle{nullptr, nullptr, nullptr}; }"
        );
        source.Add("    auto* holder = new T(value);");
        source.Add(
            "    return HosihikariSharedHandle{holder, const_cast<void*>(static_cast<void const*>(&*holder)), &hs_release_game_ref_handle<T>};"
        );
        source.Add("}");
        source.Add("");
        source.Add("template <class T>");
        source.Add(
            "[[maybe_unused]] T const& hs_game_ref_from_handle(HosihikariSharedHandle handle)"
        );
        source.Add("{");
        source.Add(
            "    if (handle.holder == nullptr) { throw std::invalid_argument(\"empty game reference handle\"); }"
        );
        source.Add("    return *static_cast<T const*>(handle.holder);");
        source.Add("}");
        source.Add("");

        var layoutsByQualifiedName = new Dictionary<string, LayoutInfo>(StringComparer.Ordinal);
        foreach (var declaration in records.OfType<DeclarationRecord>())
        {
            if (layouts.TryGetValue(declaration.Id, out var declarationLayout))
            {
                layoutsByQualifiedName[declaration.QualifiedName] = declarationLayout;
            }
        }

        var bodies = new string[functions.Count];
        Parallel.For(
            0,
            functions.Count,
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
            index =>
            {
                var builder = new System.Text.StringBuilder();
                foreach (
                    var line in EmitSymbolFunction(
                        functions[index],
                        configuration,
                        members,
                        layouts,
                        layoutsByQualifiedName,
                        stringDestructor is not null
                    )
                )
                {
                    builder.Append(line).Append((char)10);
                }

                builder.Append((char)10);
                bodies[index] = builder.ToString();
            }
        );
        foreach (var body in bodies)
        {
            source.Add(body[..^1]);
        }

        source.Add("const HosihikariBindingTableV1 kTable{");
        source.Add("    std::uint32_t{1},");
        source.Add("    static_cast<std::uint32_t>(sizeof(HosihikariBindingTableV1)),");
        foreach (var function in functions)
        {
            source.Add($"    &{function.CppName}{function.DefinitionSuffix},");
        }

        source.Add("};");
        source.Add("");
        source.Add("}  // namespace");
        source.Add("");
        source.Add(
            "extern \"C\" HOSIHIKARI_SHIM_EXPORT const HosihikariBindingTableV1* hosihikari_get_binding_table_v1()"
        );
        source.Add("{");
        source.Add("    return &kTable;");
        source.Add("}");
        source.Add("");
        source.Add(
            "extern \"C\" HOSIHIKARI_SHIM_EXPORT const char* hosihikari_get_last_error() noexcept"
        );
        source.Add("{");
        source.Add("    return hosihikari::abi::lastError();");
        source.Add("}");

        Write(directory, header, source);
    }

    private static void AppendSymbolResolution(
        List<string> source,
        string os,
        string targetModule,
        bool resolveByName
    )
    {
        if (resolveByName)
        {
            // The carrier resolves a mangled name to an address at run time; there is no
            // address in the IR to prefer. The lookup function is found dynamically so the
            // shim has no link-time dependency on the preloader.
            source.Add("using HsResolveSymbol = void* (*)(char const* symbolName);");
            source.Add("");
            source.Add("inline HsResolveSymbol hs_preloaderResolve()");
            source.Add("{");
            source.Add("#ifdef _WIN32");
            source.Add("    static HsResolveSymbol const resolve = []() -> HsResolveSymbol");
            source.Add("    {");
            source.Add("        HMODULE const module = ::GetModuleHandleW(L\"PreLoader.dll\");");
            source.Add(
                "        return module == nullptr ? nullptr : reinterpret_cast<HsResolveSymbol>(::GetProcAddress(module, \"pl_resolve_symbol\"));"
            );
            source.Add("    }();");
            source.Add("#else");
            source.Add(
                "    static HsResolveSymbol const resolve = reinterpret_cast<HsResolveSymbol>(::dlsym(RTLD_DEFAULT, \"pl_resolve_symbol\"));"
            );
            source.Add("#endif");
            source.Add("    return resolve;");
            source.Add("}");
            source.Add("");
            source.Add("inline void* hs_resolve(std::uintptr_t, char const* symbol)");
            source.Add("{");
            source.Add("    HsResolveSymbol const resolve = hs_preloaderResolve();");
            source.Add(
                "    return (resolve != nullptr && symbol != nullptr && *symbol != '\\0') ? resolve(symbol) : nullptr;"
            );
            source.Add("}");
            source.Add("");
            return;
        }

        source.Add("void* hs_resolve(std::uintptr_t offset, const char* symbol);");
        source.Add("");

        if (string.Equals(os, "windows", StringComparison.Ordinal))
        {
            var moduleNames = new List<string> { targetModule };
            if (!Path.HasExtension(targetModule))
            {
                moduleNames.Add(targetModule + ".exe");
                moduleNames.Add(targetModule + ".dll");
            }

            source.Add("std::uintptr_t hs_moduleBase()");
            source.Add("{");
            source.Add("    static std::uintptr_t const base = []");
            source.Add("    {");
            source.Add("        HMODULE module = nullptr;");
            foreach (var moduleName in moduleNames)
            {
                source.Add(
                    $"        if (module == nullptr) {{ module = ::GetModuleHandleW(L\"{EscapeCpp(moduleName)}\"); }}"
                );
            }

            source.Add("        if (module == nullptr) { module = ::GetModuleHandleW(nullptr); }");
            source.Add("        return reinterpret_cast<std::uintptr_t>(module);");
            source.Add("    }();");
            source.Add("    return base;");
            source.Add("}");
            source.Add("");
            source.Add("void* hs_resolve(std::uintptr_t offset, const char* symbol)");
            source.Add("{");
            source.Add("    std::uintptr_t const base = hs_moduleBase();");
            source.Add(
                "    if (offset != 0 && base != 0) { return reinterpret_cast<void*>(base + offset); }"
            );
            source.Add("    HMODULE const module = reinterpret_cast<HMODULE>(base);");
            source.Add(
                "    if (module == nullptr || symbol == nullptr || *symbol == '\\0') { return nullptr; }"
            );
            source.Add("    return reinterpret_cast<void*>(::GetProcAddress(module, symbol));");
            source.Add("}");
            source.Add("");
            return;
        }

        source.Add("struct HsModuleContext");
        source.Add("{");
        source.Add("    char const* name;");
        source.Add("    std::uintptr_t base;");
        source.Add("    bool found;");
        source.Add("};");
        source.Add("");
        source.Add("int hs_moduleCallback(struct dl_phdr_info* info, std::size_t, void* data)");
        source.Add("{");
        source.Add("    auto* context = static_cast<HsModuleContext*>(data);");
        source.Add("    char const* name = info->dlpi_name != nullptr ? info->dlpi_name : \"\";");
        source.Add("    char const* slash = std::strrchr(name, '/');");
        source.Add("    char const* baseName = slash != nullptr ? slash + 1 : name;");
        source.Add("    char const* requestedSlash = std::strrchr(context->name, '/');");
        source.Add(
            "    char const* requested = requestedSlash != nullptr ? requestedSlash + 1 : context->name;"
        );
        source.Add("    bool const mainModule = *baseName == '\\0';");
        source.Add("    if ((mainModule && std::strcmp(requested, \"bedrock_server\") == 0)");
        source.Add("        || std::strcmp(baseName, requested) == 0)");
        source.Add("    {");
        source.Add("        context->base = static_cast<std::uintptr_t>(info->dlpi_addr);");
        source.Add("        context->found = true;");
        source.Add("        return 1;");
        source.Add("    }");
        source.Add("");
        source.Add("    return 0;");
        source.Add("}");
        source.Add("");
        source.Add("std::uintptr_t hs_moduleBase()");
        source.Add("{");
        source.Add("    static std::uintptr_t const base = []");
        source.Add("    {");
        source.Add($"        HsModuleContext context{{\"{EscapeCpp(targetModule)}\", 0, false}};");
        source.Add("        ::dl_iterate_phdr(&hs_moduleCallback, &context);");
        source.Add("        return context.found ? context.base : 0;");
        source.Add("    }();");
        source.Add("    return base;");
        source.Add("}");
        source.Add("");
        source.Add("void* hs_dynamicModule()");
        source.Add("{");
        source.Add("    static void* const handle = []");
        source.Add("    {");
        source.Add(
            $"        void* loaded = ::dlopen(\"{EscapeCpp(targetModule)}\", RTLD_LAZY | RTLD_NOLOAD);"
        );
        source.Add("        if (loaded == nullptr)");
        source.Add("        {");
        source.Add(
            $"            loaded = ::dlopen(\"{EscapeCpp(targetModule)}\", RTLD_LAZY | RTLD_GLOBAL);"
        );
        source.Add("        }");
        source.Add("");
        source.Add("        return loaded;");
        source.Add("    }();");
        source.Add("    return handle;");
        source.Add("}");
        source.Add("");
        source.Add("void* hs_resolve(std::uintptr_t offset, const char* symbol)");
        source.Add("{");
        source.Add("    std::uintptr_t const base = hs_moduleBase();");
        source.Add(
            "    if (offset != 0 && base != 0) { return reinterpret_cast<void*>(base + offset); }"
        );
        source.Add("    if (symbol == nullptr || *symbol == '\\0') { return nullptr; }");
        source.Add("    if (void* const handle = hs_dynamicModule())");
        source.Add("    {");
        source.Add(
            "        if (void* const address = ::dlsym(handle, symbol)) { return address; }"
        );
        source.Add("    }");
        source.Add("");
        source.Add("    return ::dlsym(RTLD_DEFAULT, symbol);");
        source.Add("}");
        source.Add("");
    }

    private static IEnumerable<string> EmitSymbolFunction(
        AbiFunction function,
        IrConfiguration configuration,
        IReadOnlyDictionary<string, MemberRecord> members,
        IReadOnlyDictionary<string, LayoutInfo> layouts,
        IReadOnlyDictionary<string, LayoutInfo> layoutsByQualifiedName,
        bool destroyStringViaGame
    )
    {
        var returnType = AbiPlan.CppType(function.ReturnKind);
        if (function.InlineBody)
        {
            foreach (var line in EmitInlineBodySymbolFunction(function))
            {
                yield return line;
            }

            yield break;
        }
        if (function.Kind == AbiFunctionKind.Get && function.Static)
        {
            if (
                !members.TryGetValue(function.MemberId ?? "", out var staticField)
                || (
                    staticField.Symbol is null
                    && staticField.Rva is null
                    && staticField.Address is null
                )
            )
            {
                yield return $"static {returnType} {function.CppName}() try";
                yield return "{";
                yield return "    setLastError(\"the static field symbol is unavailable\");";
                yield return "    " + DefaultReturn(function.ReturnKind);
                foreach (var line in SymbolCatchTail(function.ReturnKind))
                {
                    yield return line;
                }

                yield break;
            }

            var (staticOffset, staticSymbol) = SymbolFacts(staticField, configuration.Os);
            yield return $"static {returnType} {function.CppName}() try";
            yield return "{";
            yield return $"    static auto const hs_target = hs_resolve({staticOffset}, {CppLiteral(staticSymbol)});";
            yield return "    if (hs_target == nullptr)";
            yield return "    {";
            yield return "        setLastError(\"symbol was not resolved\");";
            yield return "        " + DefaultReturn(function.ReturnKind);
            yield return "    }";
            if (function.ReturnKind == AbiKind.StringView)
            {
                if (AbiPlan.IsStringType(function.NativeReturnType))
                {
                    yield return "    auto const* hs_text = static_cast<std::string const*>(hs_target);";
                    yield return "    return HosihikariStringView{hs_text->data(), hs_text->size()};";
                }
                else
                {
                    yield return "    auto const* hs_text = static_cast<char const*>(hs_target);";
                    yield return "    return HosihikariStringView{hs_text, std::strlen(hs_text)};";
                }
            }
            else if (function.ReturnKind == AbiKind.Opaque)
            {
                yield return "    return hs_target;";
            }
            else
            {
                var staticType = AbiPlan.CppType(function.ReturnKind);
                yield return $"    return *reinterpret_cast<{staticType} const*>(hs_target);";
            }

            foreach (var line in SymbolCatchTail(function.ReturnKind))
            {
                yield return line;
            }

            yield break;
        }

        var parameters = new List<string>();
        if (function.Kind != AbiFunctionKind.Create && !function.Static)
        {
            parameters.Add("void* hs_self");
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.IsVector || parameter.Kind == AbiKind.Placeholder)
            {
                continue;
            }

            var name = CppParameterName(parameter, index);
            if (parameter.Kind == AbiKind.StringView)
            {
                parameters.Add($"const char* {name}_data");
                parameters.Add($"std::size_t {name}_size");
            }
            else if (parameter.Kind == AbiKind.Opaque)
            {
                parameters.Add($"void* {name}");
            }
            else
            {
                parameters.Add($"{AbiPlan.CppType(parameter.Kind)} {name}");
            }
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (!parameter.IsVector)
            {
                continue;
            }

            var name = CppParameterName(parameter, index);
            if (parameter.VectorElementKind == AbiKind.Opaque)
            {
                parameters.Add($"void* const* {name}_data");
            }
            else
            {
                var elementType =
                    parameter.VectorElementKind == AbiKind.StringView
                        ? "HosihikariStringView"
                        : AbiPlan.CppType(parameter.VectorElementKind);
                parameters.Add($"const {elementType}* {name}_data");
            }

            parameters.Add($"std::size_t {name}_count");
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.IsOptional)
            {
                parameters.Add($"bool {CppParameterName(parameter, index)}_hasValue");
            }
        }

        if (function.NeedsPresenceFlag)
        {
            parameters.Add("bool* hs_hasValue");
        }

        if (function.MutableStringOutRef)
        {
            parameters.Add("HosihikariStringView* hs_strOut");
        }

        if (function.CppTemplateArgument is not null)
        {
            yield return "template <class P>";
        }

        yield return $"static {returnType} {function.CppName}({string.Join(", ", parameters)}) try";
        yield return "{";
        // The error slot is thread local and sticky, so a call that succeeds must not let the
        // caller read what the previous one left behind.
        yield return "    clearLastError();";

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.Kind != AbiKind.StringView)
            {
                continue;
            }

            var name = CppParameterName(parameter, index);
            var stringType = AbiPlan.IsStringViewType(parameter.NativeType)
                ? "std::basic_string_view<char>"
                : "std::basic_string<char>";
            yield return $"    {stringType} hs_str{index}({name}_data, {name}_size);";
        }

        if (function.MutableStringOutRef)
        {
            var mutableIndex = function.Parameters.FindIndex(parameter =>
                parameter.IsMutableString
            );
            yield return $"    hs_string_out_guard hs_strOutGuard(hs_str{mutableIndex}, hs_strOut);";
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            var optionalType = SymbolOptionalType(parameter, layoutsByQualifiedName);
            if (optionalType is null)
            {
                continue;
            }

            var name = CppParameterName(parameter, index);
            if (parameter.IsOptionalRecord)
            {
                var optionalRecordLayout = OptionalRecordLayout(
                    parameter.OptionalInnerType,
                    layoutsByQualifiedName
                )!;
                var size = optionalRecordLayout.Size.ToString(CultureInfo.InvariantCulture);
                var align = (
                    optionalRecordLayout.Align > 0 ? optionalRecordLayout.Align : 8
                ).ToString(CultureInfo.InvariantCulture);
                yield return $"    {optionalType} hs_opt{index};";
                yield return $"    if ({name}_hasValue) {{ hs_blob<{size}, {align}> hs_blob{index}{{}}; std::memcpy(hs_blob{index}.data, {name}, {size}); hs_opt{index} = hs_blob{index}; }}";
                continue;
            }

            yield return $"    {optionalType} hs_opt{index};";
            yield return $"    if ({name}_hasValue) {{ hs_opt{index} = {SymbolOptionalArgument(parameter, index)}; }}";
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.Kind != AbiKind.Shared)
            {
                continue;
            }

            var name = CppParameterName(parameter, index);
            if (parameter.IsGameRefParam)
            {
                // The handle keeps a copy of the storage record; hand the record back as it
                // is and lock a weak one for the call.
                var gameRefType = AbiPlan.StripTopLevelQualifiers(parameter.NativeType).Trim();
                // The call parameter is the wrapper by value, so the record is copied in.
                yield return parameter.IsWeakPtr
                    ? $"    auto hs_weak{index} = hs_game_ref_from_handle<{gameRefType}>({name});"
                    : $"    auto hs_shared{index} = hs_game_ref_from_handle<{gameRefType}>({name});";
            }
            else if (parameter.IsWeakPtr)
            {
                yield return $"    auto hs_weak{index} = hs_weak_from_handle<void>({name});";
            }
            else
            {
                yield return $"    auto hs_shared{index} = hs_shared_from_handle<void>({name});";
            }
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (!parameter.IsVector)
            {
                continue;
            }

            var name = CppParameterName(parameter, index);
            if (
                parameter.VectorKind == VectorParameterKind.Span
                || parameter.VectorKind == VectorParameterKind.InitializerList
            )
            {
                // The callee receives the view itself: gsl::span stores {size, pointer} and
                // an initializer_list / buffer_span stores {begin, end}, both over the
                // caller's buffer.
                yield return parameter.VectorKind == VectorParameterKind.Span
                    ? $"    HosihikariSpanView hs_vec{index}{{ {name}_count, {name}_data }};"
                    : $"    HosihikariInitListView hs_vec{index}{{ {name}_data, {name}_data + {name}_count }};";
                continue;
            }

            if (parameter.VectorElementKind == AbiKind.StringView)
            {
                var helper = AbiPlan.IsStringViewType(parameter.VectorElementType ?? "")
                    ? "hs_make_string_view_vector"
                    : "hs_make_string_vector";
                yield return $"    auto hs_vec{index} = {helper}({name}_data, {name}_count);";
                continue;
            }

            if (parameter.VectorElementKind == AbiKind.Opaque)
            {
                if (parameter.VectorElementOwnership == ArrayElementOwnership.None)
                {
                    // Pointer elements stay pointer-sized and surface as nint[].
                    yield return $"    auto hs_vec{index} = hs_make_vector<void*>({name}_data, {name}_count);";
                    continue;
                }

                if (
                    parameter.VectorElementNativeType is null
                    || !layoutsByQualifiedName.TryGetValue(
                        parameter.VectorElementNativeType,
                        out var elementLayout
                    )
                    || elementLayout.Size <= 0
                )
                {
                    yield return $"    setLastError(\"the layout of {EscapeCpp(parameter.VectorElementNativeType ?? "the vector element")} is unavailable\");";
                    yield return "    " + DefaultReturn(function.ReturnKind);
                    foreach (var line in SymbolCatchTail(function.ReturnKind))
                    {
                        yield return line;
                    }

                    yield break;
                }

                var elementAlign = elementLayout.Align > 0 ? elementLayout.Align : 8;
                yield return $"    auto hs_vec{index} = hs_make_blob_vector<{elementLayout.Size.ToString(CultureInfo.InvariantCulture)}, {elementAlign.ToString(CultureInfo.InvariantCulture)}>({name}_data, {name}_count);";
                continue;
            }

            yield return $"    auto hs_vec{index} = hs_make_vector<{AbiPlan.CppType(parameter.VectorElementKind)}>({name}_data, {name}_count);";
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (!parameter.IsByValueRecord)
            {
                continue;
            }

            if (
                parameter.ByValueDeclarationId is null
                || !layouts.TryGetValue(parameter.ByValueDeclarationId, out var parameterLayout)
                || parameterLayout.Size <= 0
            )
            {
                yield return $"    setLastError(\"the layout of {EscapeCpp(parameter.NativeType)} is unavailable\");";
                yield return "    " + DefaultReturn(function.ReturnKind);
                foreach (var line in SymbolCatchTail(function.ReturnKind))
                {
                    yield return line;
                }

                yield break;
            }

            if (
                parameterLayout.Size <= 8
                && parameter.ByValueTriviallyCopyable
                && parameter.ByValueTriviallyDestructible
            )
            {
                // Small trivial records are passed in a register; the call argument reads
                // the handle's bytes directly.
                continue;
            }

            var align = parameterLayout.Align > 0 ? parameterLayout.Align : 8;
            var name = CppParameterName(parameter, index);
            yield return $"    alignas({align.ToString(CultureInfo.InvariantCulture)}) unsigned char hs_arg{index}Storage[{parameterLayout.Size.ToString(CultureInfo.InvariantCulture)}];";

            if (parameter.ByValueTriviallyCopyable)
            {
                yield return $"    std::memcpy(hs_arg{index}Storage, {name}, static_cast<std::size_t>({parameterLayout.Size.ToString(CultureInfo.InvariantCulture)}));";
                continue;
            }

            // A record that is not trivially copyable is non-trivial for calls even when its
            // destructor is trivial, so the copy must run the user-provided copy constructor
            // instead of reproducing its bytes.
            MemberRecord? copyConstructor = null;
            if (parameter.ByValueDeclarationId is not null)
            {
                copyConstructor = members.Values.FirstOrDefault(member =>
                    string.Equals(
                        member.DeclarationId,
                        parameter.ByValueDeclarationId,
                        StringComparison.Ordinal
                    )
                    && member.Kind == "constructor"
                    && member.Access == "public"
                    && IsCopyConstructorRecord(
                        member,
                        parameter.NativePointee ?? parameter.NativeType
                    )
                    && HasDispatchSymbol(member)
                );
            }

            if (copyConstructor is null)
            {
                if (parameter.ByValueTriviallyDestructible)
                {
                    // No copy constructor record was emitted for a trivially destructible
                    // record; its implicit copy constructor is trivial, so the bytes move.
                    yield return $"    std::memcpy(hs_arg{index}Storage, {name}, static_cast<std::size_t>({parameterLayout.Size.ToString(CultureInfo.InvariantCulture)}));";
                    continue;
                }

                yield return $"    setLastError(\"the copy constructor of {EscapeCpp(parameter.NativeType)} was not found\");";
                yield return "    " + DefaultReturn(function.ReturnKind);
                foreach (var line in SymbolCatchTail(function.ReturnKind))
                {
                    yield return line;
                }

                yield break;
            }

            var (copyOffset, copySymbol) = SymbolFacts(copyConstructor, configuration.Os);
            yield return $"    static auto const hs_arg{index}Copy = hs_resolve({copyOffset}, {CppLiteral(copySymbol)});";
            yield return $"    if (hs_arg{index}Copy == nullptr)";
            yield return "    {";
            yield return $"        setLastError(\"the copy constructor of {EscapeCpp(parameter.NativeType)} was not resolved\");";
            yield return "        " + DefaultReturn(function.ReturnKind);
            yield return "    }";
            yield return $"    reinterpret_cast<void (*)(void*, void const*)>(const_cast<void*>(hs_arg{index}Copy))(hs_arg{index}Storage, {name});";
        }

        if (
            function.FieldBitOffset is { } bitfieldOffset
            && function.Kind is AbiFunctionKind.Get or AbiFunctionKind.Set
            && function.FieldBitWidth is { } bitfieldWidth
        )
        {
            // A bitfield never crosses its declared storage unit; copy the bytes that hold
            // the field into a zeroed word, shift past the leading bits and mask the width.
            // Reading through memcpy keeps unaligned fields from touching neighbouring
            // storage.
            var bitShift = (int)(bitfieldOffset % 8);
            var fieldByteOffset = bitfieldOffset / 8;
            var fieldByteCount = (bitShift + bitfieldWidth + 7) / 8;
            var fieldMask =
                bitfieldWidth >= 64
                    ? "~std::uint64_t{0}"
                    : $"((std::uint64_t{{1}} << {bitfieldWidth}) - 1)";
            if (function.Kind == AbiFunctionKind.Get)
            {
                yield return "    std::uint64_t hs_bits = 0;";
                yield return $"    std::memcpy(&hs_bits, static_cast<unsigned char const*>(hs_self) + {fieldByteOffset}, {fieldByteCount});";
                yield return $"    hs_bits = (hs_bits >> {bitShift}) & {fieldMask};";
                if (function.ReturnKind == AbiKind.Bool)
                {
                    yield return "    return hs_bits != 0;";
                }
                else if (
                    function.ReturnKind is AbiKind.I8 or AbiKind.I16 or AbiKind.I32 or AbiKind.I64
                )
                {
                    yield return $"    return static_cast<{AbiPlan.CppType(function.ReturnKind)}>(static_cast<std::int64_t>(hs_bits << (64 - {bitfieldWidth})) >> (64 - {bitfieldWidth}));";
                }
                else
                {
                    yield return $"    return static_cast<{AbiPlan.CppType(function.ReturnKind)}>(hs_bits);";
                }
            }
            else
            {
                var value = CppParameterName(function.Parameters[0], 0);
                yield return "    std::uint64_t hs_bits = 0;";
                yield return $"    std::memcpy(&hs_bits, static_cast<unsigned char*>(hs_self) + {fieldByteOffset}, {fieldByteCount});";
                yield return $"    hs_bits = (hs_bits & ~({fieldMask} << {bitShift})) | ((static_cast<std::uint64_t>({value}) & {fieldMask}) << {bitShift});";
                yield return $"    std::memcpy(static_cast<unsigned char*>(hs_self) + {fieldByteOffset}, &hs_bits, {fieldByteCount});";
            }

            foreach (var line in SymbolCatchTail(function.ReturnKind))
            {
                yield return line;
            }

            yield break;
        }

        if (
            function.FieldBitOffset is { } fieldBits
            && function.Kind is AbiFunctionKind.Get or AbiFunctionKind.Set
        )
        {
            var byteOffset = fieldBits / 8;
            if (function.Kind == AbiFunctionKind.Get)
            {
                if (function.FieldAddress)
                {
                    yield return $"    return const_cast<void*>(static_cast<void const*>(static_cast<unsigned char const*>(hs_self) + {byteOffset.ToString(CultureInfo.InvariantCulture)}));";
                }
                else if (function.ReturnKind == AbiKind.Opaque)
                {
                    yield return $"    return *reinterpret_cast<void* const*>(static_cast<unsigned char const*>(hs_self) + {byteOffset.ToString(CultureInfo.InvariantCulture)});";
                }
                else if (function.IsBitset)
                {
                    // std::bitset has no conversion operator; read the storage as the integer
                    // the field is aliased to.
                    var nativeType = AbiPlan.CppType(function.ReturnKind);
                    yield return $"    return static_cast<{returnType}>(*reinterpret_cast<{nativeType} const*>(static_cast<unsigned char const*>(hs_self) + {byteOffset.ToString(CultureInfo.InvariantCulture)}));";
                }
                else
                {
                    var nativeType = AbiPlan.CppType(function.ReturnKind);
                    yield return $"    return static_cast<{returnType}>(static_cast<unsigned char const*>(hs_self)[{byteOffset.ToString(CultureInfo.InvariantCulture)}] * 0 + *reinterpret_cast<{nativeType} const*>(static_cast<unsigned char const*>(hs_self) + {byteOffset.ToString(CultureInfo.InvariantCulture)}));";
                }
            }
            else
            {
                var parameter = function.Parameters[0];
                var name = CppParameterName(parameter, 0);
                if (parameter.Kind == AbiKind.Opaque)
                {
                    yield return $"    *reinterpret_cast<void**>(static_cast<unsigned char*>(hs_self) + {byteOffset.ToString(CultureInfo.InvariantCulture)}) = {name};";
                }
                else
                {
                    var nativeType = AbiPlan.CppType(parameter.Kind);
                    yield return $"    *reinterpret_cast<{nativeType}*>(static_cast<unsigned char*>(hs_self) + {byteOffset.ToString(CultureInfo.InvariantCulture)}) = static_cast<{nativeType}>({name});";
                }
            }

            foreach (var line in SymbolCatchTail(function.ReturnKind))
            {
                yield return line;
            }

            yield break;
        }

        MemberRecord? entry = null;
        if (function.Kind == AbiFunctionKind.Destroy)
        {
            entry =
                members.Values.FirstOrDefault(member =>
                    string.Equals(
                        member.DeclarationId,
                        function.DeclarationId,
                        StringComparison.Ordinal
                    )
                    && string.Equals(member.Kind, "destructor", StringComparison.Ordinal)
                    && string.Equals(member.Access, "public", StringComparison.Ordinal)
                    && HasDispatchSymbol(member)
                )
                ?? members.Values.FirstOrDefault(member =>
                    string.Equals(
                        member.DeclarationId,
                        function.DeclarationId,
                        StringComparison.Ordinal
                    )
                    && string.Equals(member.Kind, "destructor", StringComparison.Ordinal)
                    && string.Equals(member.Access, "public", StringComparison.Ordinal)
                );
        }
        else if (function.MemberId is not null)
        {
            members.TryGetValue(function.MemberId, out entry);
        }

        // A direct symbol or RVA is preferred: it addresses the implementation the
        // IR recorded, while a vtable slot can point at an ICF-folded or adjacent
        // entry when the original layout is ambiguous. A pure virtual method has no
        // implementation symbol, so its call always goes through the object's vtable.
        var virtualCall =
            function.Kind == AbiFunctionKind.Method
            && !function.Static
            && entry is { Virtual: true, VTableIndex: not null }
            && (
                entry.Pure
                || string.IsNullOrWhiteSpace(entry.Symbol)
                    && entry.Rva is null
                    && entry.Address is null
                    && string.IsNullOrWhiteSpace(entry.MangledName)
            );
        // A virtual method carries both a symbol and a slot. The symbol is preferred, but
        // an implementation whose symbol is not exported (the leveldb::Env overrides, the
        // WebRTC classes) is still reachable through the object's vtable; fall back to the
        // slot when the lookup is empty.
        var virtualFallback =
            function.Kind == AbiFunctionKind.Method
            && !virtualCall
            && entry is { Virtual: true, VTableIndex: not null };
        LayoutInfo? layout = null;
        if (function.Kind is AbiFunctionKind.Create or AbiFunctionKind.Destroy)
        {
            layouts.TryGetValue(function.DeclarationId, out layout);
        }

        var hasTarget = virtualCall || entry is not null && HasDispatchSymbol(entry);
        if (!hasTarget && function.Kind != AbiFunctionKind.Destroy)
        {
            yield return $"    setLastError(\"symbol dispatch has no entry for {EscapeCpp(function.DeclarationId)} in {EscapeCpp(configuration.Id)}\");";
            yield return "    " + DefaultReturn(function.ReturnKind);
            foreach (var line in SymbolCatchTail(function.ReturnKind))
            {
                yield return line;
            }

            yield break;
        }

        if (function.Kind == AbiFunctionKind.Create)
        {
            if (layout is null || layout.Size <= 0)
            {
                yield return $"    setLastError(\"the layout of {EscapeCpp(function.DeclarationId)} is unavailable\");";
                yield return "    " + DefaultReturn(function.ReturnKind);
                foreach (var line in SymbolCatchTail(function.ReturnKind))
                {
                    yield return line;
                }

                yield break;
            }
        }

        if (virtualCall)
        {
            // The IR index is relative to the address point: Windows records the raw slot,
            // and the Linux reader subtracts the two Itanium prefix entries already.
            var index = entry!.VTableIndex!.Value;
            yield return "    auto* const hs_vtable = *reinterpret_cast<void***>(hs_self);";
            yield return $"    auto const hs_target = hs_vtable[{index.ToString(CultureInfo.InvariantCulture)}];";
        }
        else if (entry is not null)
        {
            var (offset, symbol) = SymbolFacts(entry, configuration.Os);
            if (function.Kind == AbiFunctionKind.Destroy)
            {
                yield return $"    static auto const hs_dtor = hs_resolve({offset}, {CppLiteral(symbol)});";
            }
            else if (virtualFallback)
            {
                var index = entry.VTableIndex!.Value;
                yield return $"    static auto const hs_symbol = hs_resolve({offset}, {CppLiteral(symbol)});";
                yield return "    void const* hs_target = hs_symbol;";
                yield return "    if (hs_target == nullptr)";
                yield return "    {";
                yield return "        auto* const hs_vtable = *reinterpret_cast<void***>(hs_self);";
                yield return $"        hs_target = hs_vtable[{index.ToString(CultureInfo.InvariantCulture)}];";
                yield return "    }";
            }
            else
            {
                yield return $"    static auto const hs_target = hs_resolve({offset}, {CppLiteral(symbol)});";
            }
        }
        else if (function.Kind == AbiFunctionKind.Destroy)
        {
            yield return "    void const* const hs_dtor = nullptr;";
        }
        else
        {
            yield return "    void const* const hs_target = nullptr;";
        }

        if (function.Kind != AbiFunctionKind.Destroy)
        {
            yield return "    if (hs_target == nullptr)";
            yield return "    {";
            yield return "        setLastError(\"symbol was not resolved\");";
            yield return "        " + DefaultReturn(function.ReturnKind);
            yield return "    }";
        }

        if (function.Kind == AbiFunctionKind.Create)
        {
            var align = layout!.Align > 0 ? layout.Align : 8;
            yield return $"    hs_owned_allocation hs_memoryOwnership(static_cast<std::size_t>({layout.Size.ToString(CultureInfo.InvariantCulture)}), {align.ToString(CultureInfo.InvariantCulture)});";
            yield return "    auto* const hs_memory = hs_memoryOwnership.pointer;";
        }

        var ownedRecordReturn =
            function.Kind == AbiFunctionKind.Method
            && function.ReturnKind == AbiKind.Opaque
            && function.ReturnOwned
            && !function.ReturnUniquePtr
            && !function.ReturnOptional
            && !function.NativeReturnType.TrimEnd().EndsWith("*", StringComparison.Ordinal)
            && !function.NativeReturnType.TrimEnd().EndsWith("&", StringComparison.Ordinal);
        LayoutInfo? returnLayout = null;
        if (ownedRecordReturn && function.ReturnDeclarationId is not null)
        {
            layouts.TryGetValue(function.ReturnDeclarationId, out returnLayout);
        }

        var smallRecordReturn =
            ownedRecordReturn && function.ReturnTriviallyCopyable && returnLayout is { Size: <= 8 };
        var largeRecordReturn = ownedRecordReturn && !smallRecordReturn;
        var returnNeedsCopy = false;
        MemberRecord? returnCopyConstructor = null;
        MemberRecord? returnDestructor = null;
        if (returnNeedsCopy && function.ReturnDeclarationId is not null)
        {
            foreach (
                var member in members.Values.Where(member =>
                    string.Equals(
                        member.DeclarationId,
                        function.ReturnDeclarationId,
                        StringComparison.Ordinal
                    )
                )
            )
            {
                if (
                    member.Kind == "destructor"
                    && member.Access == "public"
                    && HasDispatchSymbol(member)
                )
                {
                    returnDestructor = member;
                }
                else if (
                    member.Kind == "constructor"
                    && member.Access == "public"
                    && IsCopyConstructorRecord(member, function.NativeReturnType)
                    && HasDispatchSymbol(member)
                )
                {
                    returnCopyConstructor = member;
                }
            }
        }

        if (returnNeedsCopy && (returnCopyConstructor is null || returnDestructor is null))
        {
            yield return $"    setLastError(\"the copy or destructor symbol of {EscapeCpp(function.NativeReturnType)} is unavailable\");";
            yield return "    " + DefaultReturn(function.ReturnKind);
            foreach (var line in SymbolCatchTail(function.ReturnKind))
            {
                yield return line;
            }

            yield break;
        }

        if (ownedRecordReturn && (returnLayout is null || returnLayout.Size <= 0))
        {
            yield return $"    setLastError(\"the layout of {EscapeCpp(function.NativeReturnType)} is unavailable\");";
            yield return "    " + DefaultReturn(function.ReturnKind);
            foreach (var line in SymbolCatchTail(function.ReturnKind))
            {
                yield return line;
            }

            yield break;
        }

        // A vector return is read as a standard three-pointer vector view. Element bytes stay
        // valid until the caller copies them; queued records are released without destructors.
        var arrayReturn = function.ReturnKind == AbiKind.ArrayView;
        var spanReturn = function.ReturnSpan;
        var borrowedVectorReturn =
            arrayReturn
            && (
                AbiPlan.IsPointerType(function.NativeReturnType)
                || AbiPlan.IsReferenceType(function.NativeReturnType)
            );
        string? vectorElementType = null;
        LayoutInfo? vectorElementLayout = null;
        if (arrayReturn)
        {
            switch (function.ArrayElementKind)
            {
                case AbiKind.StringView:
                    vectorElementType = AbiPlan.IsStringViewType(function.ArrayElementType ?? "")
                        ? "std::basic_string_view<char>"
                        : "std::basic_string<char>";
                    break;
                case AbiKind.Opaque
                    when function.ArrayElementOwnership == ArrayElementOwnership.None:
                    vectorElementType = "void*";
                    break;
                case AbiKind.Opaque:
                    if (
                        function.ArrayElementNativeType is null
                        || !layoutsByQualifiedName.TryGetValue(
                            function.ArrayElementNativeType,
                            out vectorElementLayout
                        )
                        || vectorElementLayout.Size <= 0
                    )
                    {
                        yield return $"    setLastError(\"the layout of {EscapeCpp(function.ArrayElementNativeType ?? "the vector element")} is unavailable\");";
                        yield return "    " + DefaultReturn(function.ReturnKind);
                        foreach (var line in SymbolCatchTail(function.ReturnKind))
                        {
                            yield return line;
                        }

                        yield break;
                    }

                    var elementAlign =
                        vectorElementLayout.Align > 0 ? vectorElementLayout.Align : 8;
                    vectorElementType =
                        $"hs_blob<{vectorElementLayout.Size.ToString(CultureInfo.InvariantCulture)}, {elementAlign.ToString(CultureInfo.InvariantCulture)}>";
                    break;
                default:
                    vectorElementType = AbiPlan.CppType(function.ArrayElementKind);
                    break;
            }
        }

        var callParameters = new List<string>();
        if (!function.Static)
        {
            callParameters.Add("void*");
        }

        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.IsVector)
            {
                callParameters.Add(
                    parameter.VectorKind switch
                    {
                        VectorParameterKind.Span => "HosihikariSpanView",
                        VectorParameterKind.InitializerList => "HosihikariInitListView",
                        _ => "void*",
                    }
                );
                continue;
            }

            if (parameter.Kind == AbiKind.Placeholder)
            {
                callParameters.Add(
                    parameter.SpecialValue == SpecialValueKind.Nullopt
                        ? "std::nullopt_t"
                        : "std::nullptr_t"
                );
                continue;
            }

            var optionalType = SymbolOptionalType(parameter, layoutsByQualifiedName);
            if (optionalType is not null)
            {
                callParameters.Add(optionalType);
                continue;
            }

            if (parameter.Kind == AbiKind.Shared)
            {
                callParameters.Add(
                    parameter.IsGameRefParam
                        ? AbiPlan.StripTopLevelQualifiers(parameter.NativeType).Trim()
                    : parameter.IsWeakPtr ? "std::weak_ptr<void>"
                    : "std::shared_ptr<void>"
                );
                continue;
            }

            callParameters.Add(
                parameter.Kind switch
                {
                    AbiKind.Opaque when parameter.IsByValueRecord => ByValueRegisterType(
                        parameter,
                        layouts
                    ) ?? "void*",
                    AbiKind.Opaque => "void*",
                    AbiKind.StringView => parameter.NativeType,
                    _ => AbiPlan.CppType(parameter.Kind),
                }
            );
        }

        // An instance member uses RCX for `this` and RDX for the hidden return buffer,
        // while a free function uses RCX for the return buffer and RDX for the first
        // argument. Declare a free-function pointer with (this, result*) to match the
        // member ABI for non-trivial returns.
        var optionalReturnType = SymbolOptionalReturnType(function, layouts);
        var memberStringReturn =
            function.Kind == AbiFunctionKind.Method
            && function.ReturnKind == AbiKind.StringView
            && !function.ReturnOptional
            && !function.MutableStringOut
            && !function.NativeReturnType.TrimEnd().EndsWith("&", StringComparison.Ordinal)
            && (AbiPlan.IsStringType(function.NativeReturnType) || function.ReturnPathBuffer);
        var memberSretReturn = memberStringReturn || largeRecordReturn;

        var callReturn = function.ReturnKind switch
        {
            AbiKind.Void => "void",
            AbiKind.Opaque => "void*",
            AbiKind.StringView => function.NativeReturnType,
            _ => returnType,
        };
        if (function.Kind is AbiFunctionKind.Create or AbiFunctionKind.Destroy || memberSretReturn)
        {
            callReturn = "void";
        }
        else if (smallRecordReturn)
        {
            callReturn = RegisterType(returnLayout!);
        }

        // The native function returns void; the string result comes from the rewritten
        // argument, so the call itself has no return value.
        if (function.MutableStringOut)
        {
            callReturn = "void";
        }

        if (spanReturn)
        {
            callReturn = "void";
        }
        else if (arrayReturn)
        {
            callReturn = borrowedVectorReturn ? "void*" : "void";
            yield return $"    using HsVector = std::vector<{vectorElementType}>;";
        }

        // A typed non-trivial return through a free-function pointer would place the return
        // buffer first, which mismatches MSVC member functions. Pass the buffer explicitly and
        // construct/destroy the optional or smart pointer inside it instead. The Itanium ABI
        // puts the buffer first for members as well, and returns small trivially copyable
        // optionals in registers, so Linux uses the typed return.
        var sharedReturnType =
            function.ReturnKind == AbiKind.Shared
                ? function.ReturnGameRef
                    // The EntityContext specialization is the record the callee constructs in
                    // the return buffer; its base is not a shared_ptr.
                    ? function.ReturnGameRefType ?? function.NativeReturnType
                    : function.SharedWrapper == SharedWrapperKind.WeakPtr
                        ? "std::weak_ptr<void>"
                        : "std::shared_ptr<void>"
                : null;
        var uniquePtrReturn = function.ReturnUniquePtr;
        var manualOptionalSret =
            optionalReturnType is not null
            && string.Equals(configuration.Os, "windows", StringComparison.Ordinal);
        var manualTypedSret = manualOptionalSret || sharedReturnType is not null || uniquePtrReturn;
        var typedReturnType =
            optionalReturnType
            ?? sharedReturnType
            ?? (uniquePtrReturn ? "std::unique_ptr<void, hs_unique_void_deleter>" : null);
        if (manualTypedSret)
        {
            callReturn = "void";
        }
        else if (optionalReturnType is not null)
        {
            callReturn = optionalReturnType;
        }

        // A wrapping type keeps its own spelling for the storage and the hidden return slot,
        // so the callee sees the type it expects; only the read goes through the wrapped
        // string. TryParsePathBuffer only admits a string payload.
        var memberStringType =
            memberStringReturn && function.ReturnPathBuffer
                ? "Core::PathBuffer<" + function.NativeReturnType + ">"
                : function.NativeReturnType;
        if (memberStringReturn)
        {
            yield return $"    using HsString = {memberStringType};";
            yield return "    alignas(HsString) unsigned char hs_stringStorage[sizeof(HsString)];";
        }
        else if (largeRecordReturn)
        {
            var align = returnLayout!.Align > 0 ? returnLayout.Align : 8;
            yield return $"    hs_owned_allocation hs_recordOwnership(static_cast<std::size_t>({returnLayout.Size.ToString(CultureInfo.InvariantCulture)}), {align.ToString(CultureInfo.InvariantCulture)});";
            yield return "    auto* const hs_record = hs_recordOwnership.pointer;";
        }
        else if (arrayReturn && !borrowedVectorReturn)
        {
            yield return spanReturn
                ? "    alignas(8) unsigned char hs_spanStorage[sizeof(HosihikariArrayView)];"
                : "    alignas(HsVector) unsigned char hs_vectorStorage[sizeof(HsVector)];";
        }
        else if (manualTypedSret)
        {
            yield return $"    using HsTypedResult = {typedReturnType};";
            yield return "    alignas(HsTypedResult) unsigned char hs_typedStorage[sizeof(HsTypedResult)];";
        }

        // MSVC places the hidden return buffer after `this`; the Itanium ABI places it before
        // every explicit argument, including `this`. Static members use the first slot on both.
        var sretIndex =
            !function.Static && string.Equals(configuration.Os, "windows", StringComparison.Ordinal)
                ? 1
                : 0;
        if (
            memberStringReturn
            || largeRecordReturn
            || (arrayReturn && !borrowedVectorReturn)
            || manualTypedSret
        )
        {
            callParameters.Insert(sretIndex, memberStringReturn ? memberStringType + "*" : "void*");
        }

        yield return $"    using HsFn = {callReturn} (*)({string.Join(", ", callParameters)});";
        if (function.Kind == AbiFunctionKind.Destroy)
        {
            yield return "    auto const hs_fn = reinterpret_cast<HsFn>(const_cast<void*>(hs_dtor));";
            yield return "    if (hs_fn != nullptr) { hs_fn(hs_self); }";
            var align = layout?.Align > 0 ? layout!.Align : 8;
            yield return $"    hs_deallocate(hs_self, {align.ToString(CultureInfo.InvariantCulture)});";
            if (function.BorrowedStrings)
            {
                yield return "    hs_release_symbol_holder(hs_self);";
            }
        }
        else
        {
            yield return "    auto const hs_fn = reinterpret_cast<HsFn>(const_cast<void*>(hs_target));";

            if (returnNeedsCopy)
            {
                var (copyOffset, copySymbol) = SymbolFacts(
                    returnCopyConstructor!,
                    configuration.Os
                );
                var (dtorOffset, dtorSymbol) = SymbolFacts(returnDestructor!, configuration.Os);
                yield return $"    static auto const hs_returnCopy = hs_resolve({copyOffset}, {CppLiteral(copySymbol)});";
                yield return $"    static auto const hs_returnDtor = hs_resolve({dtorOffset}, {CppLiteral(dtorSymbol)});";
                yield return "    if (hs_returnCopy == nullptr || hs_returnDtor == nullptr)";
                yield return "    {";
                yield return "        setLastError(\"the returned record copy or destructor symbol was not resolved\");";
                yield return "        return nullptr;";
                yield return "    }";
            }

            // A class that stores string_view/reference fields keeps pointers into its
            // constructor arguments; the holder owns the strings for the object's lifetime.
            Dictionary<int, int>? borrowedStrings = null;
            if (function.Kind == AbiFunctionKind.Create && function.BorrowedStrings)
            {
                borrowedStrings = new Dictionary<int, int>();
                var ordinal = 0;
                for (var index = 0; index < function.Parameters.Count; index++)
                {
                    if (function.Parameters[index].Kind == AbiKind.StringView)
                    {
                        borrowedStrings[index] = ordinal++;
                    }
                }

                yield return "    std::unique_ptr<hs_symbol_holder> hs_holderOwnership(new hs_symbol_holder());";
                yield return "    auto* const hs_holder = hs_holderOwnership.get();";
                yield return $"    hs_holder->strings.reserve({ordinal.ToString(CultureInfo.InvariantCulture)});";
                foreach (var index in borrowedStrings.Keys.OrderBy(value => value))
                {
                    yield return $"    hs_holder->strings.emplace_back(hs_str{index});";
                }
            }

            var callArguments = new List<string>();
            if (function.Kind == AbiFunctionKind.Create)
            {
                callArguments.Add("hs_memory");
            }
            else
            {
                var sretArgument =
                    memberStringReturn ? "reinterpret_cast<HsString*>(hs_stringStorage)"
                    : largeRecordReturn ? "static_cast<void*>(hs_record)"
                    : spanReturn ? "static_cast<void*>(hs_spanStorage)"
                    : arrayReturn && !borrowedVectorReturn ? "static_cast<void*>(hs_vectorStorage)"
                    : manualTypedSret ? "static_cast<void*>(hs_typedStorage)"
                    : null;
                if (sretArgument is not null && sretIndex == 0)
                {
                    callArguments.Add(sretArgument);
                }

                if (!function.Static)
                {
                    callArguments.Add("hs_self");
                }

                if (sretArgument is not null && sretIndex == 1)
                {
                    callArguments.Add(sretArgument);
                }
            }

            for (var index = 0; index < function.Parameters.Count; index++)
            {
                var parameter = function.Parameters[index];
                var name = CppParameterName(parameter, index);
                if (SymbolOptionalType(parameter, layoutsByQualifiedName) is not null)
                {
                    callArguments.Add($"hs_opt{index}");
                    continue;
                }

                if (parameter.Kind == AbiKind.Shared)
                {
                    callArguments.Add(
                        parameter.IsWeakPtr ? $"hs_weak{index}" : $"hs_shared{index}"
                    );
                    continue;
                }

                if (parameter.IsVector)
                {
                    callArguments.Add(
                        parameter.VectorKind == VectorParameterKind.Vector
                            ? $"static_cast<void*>(&hs_vec{index})"
                            : $"hs_vec{index}"
                    );
                    continue;
                }

                callArguments.Add(
                    parameter.Kind switch
                    {
                        AbiKind.Placeholder => parameter.SpecialValue == SpecialValueKind.Nullopt
                            ? "std::nullopt"
                            : "nullptr",
                        // A borrowed-string constructor receives the holder-owned copies so the
                        // fields keep pointing at live storage after the call returns.
                        AbiKind.StringView
                            when borrowedStrings is not null
                                && borrowedStrings.TryGetValue(index, out var borrowedOrdinal) =>
                            $"hs_holder->strings[{borrowedOrdinal.ToString(CultureInfo.InvariantCulture)}]",
                        // An rvalue reference parameter has to receive an rvalue; the shim's
                        // local string is movable and is destroyed by the shim afterwards.
                        AbiKind.StringView => parameter.IsRValueReference
                            ? $"std::move(hs_str{index})"
                            : $"hs_str{index}",
                        AbiKind.Opaque when parameter.IsByValueRecord => ByValueArgument(
                            parameter,
                            index,
                            layouts
                        ),
                        _ => name,
                    }
                );
            }

            var call = $"hs_fn({string.Join(", ", callArguments)})";
            if (function.MutableStringOut)
            {
                var mutableIndex = function.Parameters.FindIndex(parameter =>
                    parameter.IsMutableString
                );
                yield return $"    {call};";
                yield return $"    g_stringResult.assign(hs_str{mutableIndex});";
                yield return "    return HosihikariStringView{g_stringResult.data(), g_stringResult.size()};";
            }
            else if (function.Kind == AbiFunctionKind.Create)
            {
                yield return $"    {call};";
                if (function.BorrowedStrings)
                {
                    yield return "    hs_register_symbol_holder(hs_memory, hs_holderOwnership.release());";
                }

                yield return "    return hs_memoryOwnership.release();";
            }
            else if (function.ReturnKind == AbiKind.Void)
            {
                yield return $"    {call};";
            }
            else if (function.ReturnKind == AbiKind.Shared)
            {
                yield return $"    {call};";
                yield return "    auto& hs_shared = *reinterpret_cast<HsTypedResult*>(hs_typedStorage);";
                yield return "    hs_typed_scope<HsTypedResult> hs_sharedScope{hs_typedStorage};";
                if (function.ReturnGameRef)
                {
                    // The record stores its object directly; the handle keeps a copy so the
                    // returned record can be destroyed with the rest of the buffer.
                    if (function.SharedWrapper == SharedWrapperKind.WeakPtr)
                    {
                        yield return "    auto hs_locked = hs_shared.lock();";
                        yield return "    auto hs_result = hs_make_game_ref_handle(hs_locked);";
                    }
                    else
                    {
                        yield return "    auto hs_result = hs_make_game_ref_handle(hs_shared);";
                    }
                }
                else if (function.SharedWrapper == SharedWrapperKind.WeakPtr)
                {
                    yield return "    auto hs_locked = hs_shared.lock();";
                    yield return "    auto hs_result = hs_make_shared_handle<void>(std::move(hs_locked));";
                }
                else if (function.SharedWrapper == SharedWrapperKind.NonOwnerPtr)
                {
                    yield return "    auto hs_result = hs_make_non_owner_handle<void>(std::move(hs_shared));";
                }
                else
                {
                    yield return "    auto hs_result = hs_make_shared_handle<void>(std::move(hs_shared));";
                }

                yield return "    return hs_result;";
            }
            else if (optionalReturnType is not null)
            {
                if (function.ReturnOptionalPointer)
                {
                    // A null pointer counts as absent, and the callee returns the optional
                    // through the pointer instead of writing it to the sret buffer.
                    yield return $"    auto const* hs_optionalPtr = {call};";
                    yield return "    if (!hs_optionalPtr) { *hs_hasValue = false; return nullptr; }";
                }

                if (manualOptionalSret)
                {
                    if (function.ReturnOptionalPointer)
                    {
                        // Materialise the pointed-to optional in the buffer so the shared
                        // extraction below reads it exactly as if the callee had written it.
                        yield return "    new (static_cast<void*>(hs_typedStorage)) std::remove_reference_t<decltype(*hs_optionalPtr)>(*hs_optionalPtr);";
                    }
                    else
                    {
                        yield return $"    {call};";
                    }

                    yield return "    auto& hs_result = *reinterpret_cast<HsTypedResult*>(hs_typedStorage);";
                    yield return "    hs_typed_scope<HsTypedResult> hs_resultScope{hs_typedStorage};";
                }
                else
                {
                    yield return function.ReturnOptionalPointer
                        ? "    auto hs_result = (*hs_optionalPtr);"
                        : $"    auto hs_result = {call};";
                }

                yield return "    *hs_hasValue = hs_result.has_value();";
                if (function.ReturnOptionalRecord)
                {
                    var optionalRecordLayout = layouts[function.ReturnDeclarationId!];
                    var size = optionalRecordLayout.Size.ToString(CultureInfo.InvariantCulture);
                    var align = (
                        optionalRecordLayout.Align > 0 ? optionalRecordLayout.Align : 8
                    ).ToString(CultureInfo.InvariantCulture);
                    if (manualOptionalSret)
                    {
                        yield return "    if (!*hs_hasValue) { return nullptr; }";
                    }
                    else
                    {
                        yield return "    if (!*hs_hasValue) { return nullptr; }";
                    }

                    yield return $"    hs_owned_allocation hs_optionalRecordOwnership(static_cast<std::size_t>({size}), {align});";
                    yield return "    auto* const hs_record = hs_optionalRecordOwnership.pointer;";
                    if (function.ReturnOptionalRecordNeedsCopy)
                    {
                        MemberRecord? optionalCopyConstructor = null;
                        MemberRecord? optionalDestructor = null;
                        foreach (
                            var member in members.Values.Where(member =>
                                string.Equals(
                                    member.DeclarationId,
                                    function.ReturnDeclarationId,
                                    StringComparison.Ordinal
                                )
                            )
                        )
                        {
                            if (
                                member.Kind == "destructor"
                                && member.Access == "public"
                                && HasDispatchSymbol(member)
                            )
                            {
                                optionalDestructor = member;
                            }
                            else if (
                                member.Kind == "constructor"
                                && member.Access == "public"
                                && IsCopyConstructorRecord(member, function.NativeReturnType)
                                && HasDispatchSymbol(member)
                            )
                            {
                                optionalCopyConstructor = member;
                            }
                        }

                        if (optionalCopyConstructor is null || optionalDestructor is null)
                        {
                            yield return "    setLastError(\"the optional payload copy or destructor symbol is unavailable\");";
                        }
                        else
                        {
                            var (copyOffset, copySymbol) = SymbolFacts(
                                optionalCopyConstructor,
                                configuration.Os
                            );
                            var (dtorOffset, dtorSymbol) = SymbolFacts(
                                optionalDestructor,
                                configuration.Os
                            );
                            yield return $"    static auto const hs_optionalCopy = hs_resolve({copyOffset}, {CppLiteral(copySymbol)});";
                            yield return $"    static auto const hs_optionalDtor = hs_resolve({dtorOffset}, {CppLiteral(dtorSymbol)});";
                            yield return "    if (hs_optionalCopy == nullptr || hs_optionalDtor == nullptr)";
                            yield return "    {";
                            yield return "        setLastError(\"the optional payload copy or destructor symbol was not resolved\");";
                            yield return "        return nullptr;";
                            yield return "    }";
                            yield return "    reinterpret_cast<void (*)(void*, void const*)>(const_cast<void*>(hs_optionalCopy))(hs_record, hs_result->data);";
                            yield return "    reinterpret_cast<void (*)(void*)>(const_cast<void*>(hs_optionalDtor))(hs_result->data);";
                        }

                        yield return "    return hs_optionalRecordOwnership.release();";
                    }
                    else
                    {
                        yield return $"    std::memcpy(hs_record, hs_result->data, static_cast<std::size_t>({size}));";
                        yield return "    return hs_optionalRecordOwnership.release();";
                    }
                }
                else if (function.ReturnKind == AbiKind.StringView)
                {
                    yield return function.ReturnPathBuffer
                        ? "    g_stringResult.assign(hs_result ? hs_result->get().data() : \"\", hs_result ? hs_result->get().size() : 0);"
                        : "    g_stringResult.assign(hs_result ? hs_result->data() : \"\", hs_result ? hs_result->size() : 0);";
                    yield return "    return HosihikariStringView{g_stringResult.data(), g_stringResult.size()};";
                }
                else
                {
                    yield return $"    auto hs_value = hs_result ? static_cast<{returnType}>(*hs_result) : {returnType}{{}};";
                    yield return "    return hs_value;";
                }
            }
            else if (memberStringReturn)
            {
                yield return $"    {call};";
                // PathBuffer stores the string as its only field, so the destructor can run on
                // the nested string itself; the read goes through get().
                yield return function.ReturnPathBuffer
                    ? "    auto& hs_result = reinterpret_cast<HsString*>(hs_stringStorage)->get();"
                    : "    auto& hs_result = *reinterpret_cast<HsString*>(hs_stringStorage);";
                yield return destroyStringViaGame
                    ? "    hs_string_scope hs_resultScope{&hs_result};"
                    : "    hs_typed_scope<HsString> hs_resultScope{hs_stringStorage};";
                yield return function.ReturnPathBuffer
                    ? "    g_stringResult.assign(hs_result.get().data(), hs_result.get().size());"
                    : "    g_stringResult.assign(hs_result.data(), hs_result.size());";
                yield return "    return HosihikariStringView{g_stringResult.data(), g_stringResult.size()};";
            }
            else if (function.ReturnKind == AbiKind.StringView)
            {
                yield return $"    auto hs_result = {call};";
                yield return "    g_stringResult.assign(hs_result.data(), hs_result.size());";
                yield return "    return HosihikariStringView{g_stringResult.data(), g_stringResult.size()};";
            }
            else if (smallRecordReturn)
            {
                yield return $"    auto hs_value = {call};";
                var align = returnLayout!.Align > 0 ? returnLayout.Align : 8;
                yield return $"    auto* const hs_record = static_cast<void*>(hs_allocate(static_cast<std::size_t>({returnLayout.Size.ToString(CultureInfo.InvariantCulture)}), {align.ToString(CultureInfo.InvariantCulture)}));";
                yield return $"    std::memcpy(hs_record, &hs_value, static_cast<std::size_t>({returnLayout.Size.ToString(CultureInfo.InvariantCulture)}));";
                yield return "    return hs_record;";
            }
            else if (spanReturn)
            {
                // gsl::span stores its size before the pointer; the C ABI view stores the
                // pointer first.
                yield return $"    {call};";
                yield return "    auto const& hs_span = *reinterpret_cast<HosihikariSpanView const*>(hs_spanStorage);";
                if (function.ArrayElementOwnership == ArrayElementOwnership.RecordCopy)
                {
                    var size = vectorElementLayout!.Size.ToString(CultureInfo.InvariantCulture);
                    var align = (
                        vectorElementLayout.Align > 0 ? vectorElementLayout.Align : 8
                    ).ToString(CultureInfo.InvariantCulture);
                    yield return "    thread_local std::vector<void*> hs_spanItems;";
                    yield return "    hs_spanItems.clear();";
                    yield return "    hs_spanItems.reserve(hs_span.size);";
                    yield return "    auto const* hs_spanBytes = static_cast<unsigned char const*>(hs_span.data);";
                    yield return "    for (std::size_t hs_i = 0; hs_i < hs_span.size; ++hs_i)";
                    yield return "    {";
                    yield return $"        hs_owned_allocation hs_copyOwnership(static_cast<std::size_t>({size}), {align});";
                    yield return "        auto* const hs_copy = hs_copyOwnership.pointer;";
                    yield return $"        std::memcpy(hs_copy, hs_spanBytes + hs_i * {size}, static_cast<std::size_t>({size}));";
                    yield return "        hs_spanItems.push_back(hs_copy);";
                    yield return "        hs_copyOwnership.release();";
                    yield return "    }";
                    yield return "    return HosihikariArrayView{hs_spanItems.data(), hs_spanItems.size()};";
                }
                else
                {
                    yield return "    return HosihikariArrayView{hs_span.data, hs_span.size};";
                }
            }
            else if (arrayReturn)
            {
                if (borrowedVectorReturn)
                {
                    // A reference or pointer result borrows the vector owned by the native side.
                    yield return $"    auto* hs_vectorResult = static_cast<HsVector*>({call});";
                    yield return "    if (hs_vectorResult == nullptr) { return HosihikariArrayView{nullptr, 0}; }";
                }
                else
                {
                    yield return $"    {call};";
                    yield return "    auto* hs_vectorResult = reinterpret_cast<HsVector*>(hs_vectorStorage);";
                }

                if (function.ArrayElementKind == AbiKind.StringView)
                {
                    yield return "    thread_local std::vector<std::string> hs_arrayStrings;";
                    yield return "    thread_local std::vector<HosihikariStringView> hs_arrayViews;";
                    yield return "    hs_arrayStrings.clear();";
                    yield return "    hs_arrayViews.clear();";
                    yield return "    hs_arrayStrings.reserve(hs_vectorResult->size());";
                    yield return "    for (auto const& item : *hs_vectorResult) { hs_arrayStrings.emplace_back(item.data(), item.size()); }";
                    yield return "    hs_arrayViews.reserve(hs_arrayStrings.size());";
                    yield return "    for (auto const& item : hs_arrayStrings) { hs_arrayViews.push_back(HosihikariStringView{item.data(), item.size()}); }";
                    if (!borrowedVectorReturn)
                    {
                        yield return "    hs_vectorResult->~HsVector();";
                    }

                    yield return "    return HosihikariArrayView{hs_arrayViews.data(), hs_arrayViews.size()};";
                }
                else if (function.ArrayElementKind == AbiKind.Opaque)
                {
                    yield return "    thread_local std::vector<void*> hs_arrayResult;";
                    yield return "    hs_arrayResult.clear();";
                    yield return "    hs_arrayResult.reserve(hs_vectorResult->size());";
                    if (function.ArrayElementOwnership == ArrayElementOwnership.None)
                    {
                        yield return "    for (auto const& item : *hs_vectorResult) { hs_arrayResult.push_back(const_cast<void*>(static_cast<void const*>(item))); }";
                    }
                    else
                    {
                        var size = vectorElementLayout!.Size.ToString(CultureInfo.InvariantCulture);
                        var align = (
                            vectorElementLayout.Align > 0 ? vectorElementLayout.Align : 8
                        ).ToString(CultureInfo.InvariantCulture);
                        yield return "    for (auto const& item : *hs_vectorResult)";
                        yield return "    {";
                        yield return $"        hs_owned_allocation hs_copyOwnership(static_cast<std::size_t>({size}), {align});";
                        yield return "        auto* const hs_copy = hs_copyOwnership.pointer;";
                        yield return $"        std::memcpy(hs_copy, item.data, static_cast<std::size_t>({size}));";
                        yield return "        hs_arrayResult.push_back(hs_copy);";
                        yield return "        hs_copyOwnership.release();";
                        yield return "    }";
                    }

                    if (!borrowedVectorReturn)
                    {
                        yield return "    hs_vectorResult->~HsVector();";
                    }

                    yield return "    return HosihikariArrayView{hs_arrayResult.data(), hs_arrayResult.size()};";
                }
                else
                {
                    var elementType = AbiPlan.CppType(function.ArrayElementKind);
                    yield return $"    thread_local std::vector<{elementType}> hs_arrayResult;";
                    yield return "    hs_arrayResult.clear();";
                    yield return "    hs_arrayResult.reserve(hs_vectorResult->size());";
                    yield return $"    for (auto const& item : *hs_vectorResult) {{ hs_arrayResult.push_back(static_cast<{elementType}>(item)); }}";
                    if (!borrowedVectorReturn)
                    {
                        yield return "    hs_vectorResult->~HsVector();";
                    }

                    yield return "    return HosihikariArrayView{hs_arrayResult.data(), hs_arrayResult.size()};";
                }
            }
            else if (function.ReturnUniquePtr)
            {
                yield return $"    {call};";
                yield return "    auto& hs_unique = *reinterpret_cast<HsTypedResult*>(hs_typedStorage);";
                yield return "    hs_typed_scope<HsTypedResult> hs_uniqueScope{hs_typedStorage};";
                yield return "    void* hs_result = hs_unique.release();";
                yield return "    return hs_result;";
            }
            else if (ownedRecordReturn)
            {
                yield return $"    {call};";
                yield return "    return hs_recordOwnership.release();";
            }
            else if (function.ReturnKind == AbiKind.Opaque)
            {
                if (function.ReturnOptional)
                {
                    yield return $"    auto hs_result = {call};";
                    yield return "    *hs_hasValue = hs_result != nullptr;";
                    yield return "    return hs_result;";
                }
                else
                {
                    yield return $"    return {call};";
                }
            }
            else
            {
                yield return $"    return static_cast<{returnType}>({call});";
            }
        }

        foreach (var line in SymbolCatchTail(function.ReturnKind))
        {
            yield return line;
        }
    }

    /// <summary>
    /// Emits a shim function that calls an inline member body directly. The declaration's
    /// header is included, so no game symbol is involved: the parameter marshalling and call
    /// site are exactly the link-carrier ones. Only the shapes symbol dispatch can express
    /// reach here (scalars, strings, opaque handles, vectors, by-value records).
    /// </summary>
    private static IEnumerable<string> EmitInlineBodySymbolFunction(AbiFunction function) =>
        // Symbol dispatch never sets TemplateCopyConstruction, so the manifest is only along for
        // the signature.
        EmitFunction(function, llAllocator: false, manifest: null!);

    private static IEnumerable<string> SymbolCatchTail(AbiKind returnKind)
    {
        yield return "}";
        yield return "catch (std::exception const& hs_error)";
        yield return "{";
        yield return "    setLastError(hs_error.what());";
        yield return "    " + DefaultReturn(returnKind);
        yield return "}";
        yield return "catch (...)";
        yield return "{";
        yield return "    setLastError(\"unknown native exception\");";
        yield return "    " + DefaultReturn(returnKind);
        yield return "}";
    }

    private static string RegisterType(LayoutInfo layout) =>
        layout.Size switch
        {
            1 => "std::uint8_t",
            2 => "std::uint16_t",
            4 => "std::uint32_t",
            8 => "std::uint64_t",
            _ => "void*",
        };

    private static LayoutInfo? ByValueLayout(
        AbiParameter parameter,
        IReadOnlyDictionary<string, LayoutInfo> layouts
    ) =>
        parameter.ByValueDeclarationId is not null
        && layouts.TryGetValue(parameter.ByValueDeclarationId, out var layout)
            ? layout
            : null;

    private static string? ByValueRegisterType(
        AbiParameter parameter,
        IReadOnlyDictionary<string, LayoutInfo> layouts
    ) =>
        // A user-provided copy constructor or destructor makes the record non-trivial for
        // calls, so the MSVC and Itanium ABIs pass it by hidden reference even when it is
        // small.
        parameter.ByValueTriviallyCopyable && parameter.ByValueTriviallyDestructible
            ? ByValueLayout(parameter, layouts)?.Size switch
            {
                1 => "std::uint8_t",
                2 => "std::uint16_t",
                4 => "std::uint32_t",
                8 => "std::uint64_t",
                _ => null,
            }
            : null;

    private static string ByValueArgument(
        AbiParameter parameter,
        int index,
        IReadOnlyDictionary<string, LayoutInfo> layouts
    )
    {
        var layout = ByValueLayout(parameter, layouts);
        var registerType = ByValueRegisterType(parameter, layouts);
        return layout is { Size: <= 8 } && registerType is not null
            ? $"*reinterpret_cast<{registerType} const*>({CppParameterName(parameter, index)})"
            : $"hs_arg{index}Storage";
    }

    private static bool HasDispatchSymbol(MemberRecord member) =>
        !string.IsNullOrWhiteSpace(member.Symbol)
        || member.Address is not null
        || member.Rva is not null
        || !string.IsNullOrWhiteSpace(member.MangledName);

    private static bool IsCopyConstructorRecord(MemberRecord member, string typeName)
    {
        if (member.Signature is null || member.Signature.Parameters.Count != 1)
        {
            return false;
        }

        var type = member.Signature.Parameters[0].Type.Trim();
        // A move constructor takes the same record by rvalue reference and must not be
        // mistaken for the copy constructor: moving from the caller's object would empty it.
        if (type.EndsWith("&&", StringComparison.Ordinal))
        {
            return false;
        }
        while (type.EndsWith("&", StringComparison.Ordinal))
        {
            type = type[..^1].TrimEnd();
        }

        type = type.Replace("const ", "", StringComparison.Ordinal)
            .Replace(" const", "", StringComparison.Ordinal)
            .Replace("volatile ", "", StringComparison.Ordinal)
            .Replace(" volatile", "", StringComparison.Ordinal)
            .Trim();
        return string.Equals(type, typeName.Trim(), StringComparison.Ordinal);
    }

    private static (string Offset, string Symbol)? StringDestructor(
        IrManifest manifest,
        IrConfiguration configuration
    )
    {
        if (
            !manifest.SupportSymbols.TryGetValue("stdStringDestructor", out var symbols)
            || !symbols.TryGetValue(configuration.Id, out var symbol)
        )
        {
            return null;
        }

        var offset = string.Equals(configuration.Os, "windows", StringComparison.Ordinal)
            ? symbol.Rva
            : symbol.Address;
        if (offset is not > 0 || string.IsNullOrWhiteSpace(symbol.Symbol))
        {
            return null;
        }

        return (
            "std::uintptr_t{" + offset.Value.ToString(CultureInfo.InvariantCulture) + "}",
            symbol.Symbol
        );
    }

    private static (string Offset, string Symbol) SymbolFacts(MemberRecord member, string os)
    {
        // A member that carries only a mangled name is resolved by name at run time.
        if (
            member.Symbol is null
            && member.Rva is null
            && member.Address is null
            && member.MangledName is not null
        )
        {
            return ("std::uintptr_t{0}", member.MangledName);
        }

        ulong? offset = string.Equals(os, "windows", StringComparison.Ordinal)
            ? member.Rva
            : member.Address;
        var value = offset is > 0 ? offset.Value : 0UL;
        var offsetText = "std::uintptr_t{" + value.ToString(CultureInfo.InvariantCulture) + "}";
        return (offsetText, member.Symbol ?? "");
    }

    private static string CppLiteral(string value) => "\"" + EscapeCpp(value) + "\"";

    private static string EscapeCpp(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
}
