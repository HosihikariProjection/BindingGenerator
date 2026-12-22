using Hosihikari.Binding.Ir;

namespace Hosihikari.Binding.Generator;

internal enum AbiKind
{
    Void,
    Bool,
    I8,
    U8,
    I16,
    U16,
    I32,
    U32,
    I64,
    U64,
    USize,
    ISize,
    F32,
    F64,
    Opaque,
    StringView,
    Callback,
    ArrayView,
    Vector,
    Shared,
    MapView,
    Placeholder,
}

internal enum AbiFunctionKind
{
    Create,
    Destroy,
    Get,
    Set,
    Method,

    /// <summary>
    /// A companion setter for a member that returns <c>std::string&amp;</c>; it is a
    /// second function on the same member, so it is not part of the field accessor pair.
    /// </summary>
    StringSetter,

    /// <summary>
    /// A static accessor returning <c>ll::event::getEventId&lt;T&gt;</c> for an event type.
    /// The value is a compile-time constant, so no listener has to spell the canonical
    /// name by hand.
    /// </summary>
    EventId,
    Cast,
    DirectorCreate,
    FreeFunction,
}

internal enum AbiCastKind
{
    None,
    Upcast,
    Downcast,
}

internal sealed class AbiParameter
{
    public string Name { get; init; } = "";

    /// <summary>
    /// The name the emitted C++ uses. A signature may repeat a parameter name (the
    /// <c>function_invoke_base::operator()</c> family spells every argument <c>args</c>), so
    /// planning replaces it with a unique one.
    /// </summary>
    public string? CppName { get; set; }

    public AbiKind Kind { get; init; }
    public string NativeType { get; init; } = "";
    public string? NativePointee { get; init; }
    public string? ByValueDeclarationId { get; init; }
    public bool IsByValueRecord { get; init; }

    /// <summary>
    /// True when a by-value record can travel in integer registers. Records that are only
    /// trivially destructible use the memory convention even when they are small.
    /// </summary>
    public bool ByValueTriviallyCopyable { get; init; }

    /// <summary>
    /// True when the record's destructor is trivial. A non-trivial destructor means the
    /// callee destroys the by-value argument; a byte copy is only a valid stand-in when the
    /// copy constructor is trivial as well.
    /// </summary>
    public bool ByValueTriviallyDestructible { get; init; }

    public bool IsPointer => AbiPlan.IsPointerType(NativeType);
    public bool IsReference { get; set; }
    public bool IsRValueReference { get; set; }
    public bool IsConst { get; set; }

    /// <summary>
    /// The signature's own spelling, before the projection unwrapped a wrapper such as
    /// <c>gsl::not_null&lt;T*&gt;</c>. A generated override has to match the base declaration
    /// exactly, so it spells this rather than the unwrapped type.
    /// </summary>
    public string? DeclaredType { get; set; }

    /// <summary>
    /// True for a non-const std::string lvalue reference. The callee rewrites the text in
    /// place, so the shim hands it a real string and reports the rewritten value back as
    /// the call result.
    /// </summary>
    public bool IsMutableString { get; init; }
    public bool IsOptional { get; init; }
    public string? OptionalInnerType { get; init; }

    /// <summary>True when the optional payload is a trivially copyable record.</summary>
    public bool IsOptionalRecord { get; init; }
    public bool IsOptionalRef { get; init; }
    public string? OptionalRefInnerType { get; init; }
    public bool IsVector { get; init; }

    /// <summary>
    /// Which array-like parameter this is. `vector` builds a std::vector from the element
    /// buffer; `span` and `initializer` pass the buffer straight through as the two-word
    /// object the native parameter expects.
    /// </summary>
    public VectorParameterKind VectorKind { get; init; } = VectorParameterKind.Vector;
    public AbiKind VectorElementKind { get; init; }
    public string? VectorElementType { get; init; }
    public string? VectorElementWrapperType { get; init; }
    public ArrayElementOwnership VectorElementOwnership { get; init; }
    public string? VectorElementNativeType { get; init; }
    public AbiKind VectorPairKeyKind { get; init; }
    public AbiKind VectorPairValueKind { get; init; }
    public string? VectorPairKeyType { get; init; }
    public string? VectorPairValueType { get; init; }
    public bool IsWeakPtr { get; init; }

    /// <summary>
    /// Which control-block wrapper a <see cref="AbiKind.Shared"/> parameter arrived as.
    /// The ABI is the same for all of them; the kind records that the handle owns a
    /// control block rather than a raw pointer.
    /// </summary>
    public SharedWrapperKind SharedWrapper { get; init; }

    /// <summary>
    /// The parameter is a game reference (<c>OwnerPtr</c>/<c>WeakRef</c>/<c>StackRefResult</c>)
    /// over <c>EntityContext</c>. The handle carries a copy of that storage record, which the
    /// shim rebinds instead of a <c>shared_ptr</c>.
    /// </summary>
    public bool IsGameRefParam { get; init; }
    public bool IsBitset { get; init; }
    public int BitsetBits { get; init; }
    public bool IsUniquePtrParam { get; init; }
    public bool IsMap { get; init; }
    public AbiKind MapKeyKind { get; init; }
    public AbiKind MapValueKind { get; init; }
    public string MapKeyNativeType { get; init; } = "";
    public string MapValueNativeType { get; init; } = "";
    public string? MapValueWrapperType { get; init; }
    public ArrayElementOwnership MapValueOwnership { get; init; }
    public string? WrapperType { get; init; }
    public AbiCallback? Callback { get; init; }
    public VariantAbiInfo? VariantInfo { get; init; }
    public TimeConversion TimeConversion { get; init; }
    public string? TimeClockType { get; init; }
    public string? TimeDurationType { get; init; }
    public SpecialValueKind SpecialValue { get; init; }
    public string? SpecialValueType { get; init; }
}

internal enum VariantOp
{
    None,
    Create,
    Index,
    Get,
}

internal enum VariantAlternativeKind
{
    String,
    Record,
    Pointer,
    Scalar,
}

internal sealed class VariantAlternative
{
    public int Index { get; init; }
    public string NativeType { get; init; } = "";
    public VariantAlternativeKind Kind { get; init; }
    public AbiKind ScalarKind { get; init; }
    public string? WrapperType { get; init; }
    public string ManagedName { get; init; } = "";
}

internal sealed class VariantAbiInfo
{
    public string NativeType { get; init; } = "";
    public string Surface { get; init; } = "";
    public string ClassName { get; init; } = "";
    public string WrapperType => "global::" + NamespaceName + "." + ClassName;
    public string NamespaceName =>
        $"Hosihikari.Binding.{TypeNames.SurfaceNamespace(Surface)}.Interop";
    public List<VariantAlternative> Alternatives { get; init; } = [];
    public List<AbiFunction> CreateFunctions { get; } = [];
    public List<AbiFunction> GetFunctions { get; } = [];
    public AbiFunction? IndexFunction { get; set; }
    public AbiFunction? DestroyFunction { get; set; }
    public bool Used { get; set; }
}

internal sealed class AbiCallback
{
    public string NativeType { get; init; } = "";
    public string ReturnNativeType { get; init; } = "";
    public AbiKind ReturnKind { get; init; }
    public List<AbiCallbackArgument> Arguments { get; init; } = [];
}

internal sealed class AbiCallbackArgument
{
    public string NativeType { get; init; } = "";
    public AbiKind Kind { get; init; }
    public bool IsReference { get; init; }
    public bool IsConst { get; init; }
    public bool IsPointer { get; init; }
}

internal enum SharedWrapperKind
{
    None,
    SharedPtr,
    WeakPtr,
    NotNull,
    Nullable,
    NonOwnerPtr,
}

internal enum SpecialValueKind
{
    None,
    TypeId,
    StrongOrdering,
    Path,
    Nullptr,
    Nullopt,
}

internal enum TimeConversion
{
    None,
    SystemTimePoint,
    ClockTimePoint,
    Duration,
}

internal enum ArrayElementOwnership
{
    None,
    UniquePtr,
    RecordCopy,
    OptionalRecordCopy,
    VariantCopy,
    PairCopy,
}

internal enum VectorParameterKind
{
    Vector,
    Span,
    InitializerList,
}

internal sealed class AbiFunction
{
    public int Index { get; set; }

    /// <summary>
    /// Stable table field name derived from the function identity. The table order remains
    /// positional, but adding a function no longer renames every call site.
    /// </summary>
    public string TableField => CppName;
    public string CppName { get; set; } = "";

    /// <summary>
    /// The template argument a guarded copy function is instantiated with, or null. The
    /// function is emitted as a template so that `if constexpr` discards the branch the
    /// payload cannot take; the table member keeps the bare name and the definition and the
    /// table entry take the argument.
    /// </summary>
    public string? CppTemplateArgument { get; set; }

    /// <summary>The argument list to append to the name at the definition and the use site.</summary>
    public string DefinitionSuffix => CppTemplateArgument is null ? "" : $"<{CppTemplateArgument}>";
    public AbiFunctionKind Kind { get; init; }
    public AbiCastKind CastKind { get; init; }
    public string? TargetCppName { get; init; }
    public string? TargetDeclarationId { get; init; }
    public int DirectorConstructorParameterCount { get; init; }
    public List<AbiParameter> DirectorCallbackParameters { get; init; } = [];
    public AbiKind DirectorReturnKind { get; init; }
    public string DirectorReturnNativeType { get; init; } = "void";
    public bool DirectorMethodIsConst { get; init; }
    public string Surface { get; init; } = "";
    public string DeclarationId { get; init; } = "";
    public string? MemberId { get; init; }
    public string ClassCppName { get; init; } = "";
    public DeclarationName ClassName { get; init; }
    public string NativeMemberName { get; init; } = "";

    /// <summary>
    /// Name to call instead of <see cref="NativeMemberName"/>. Only set for a <c>$</c> mirror:
    /// the mirror is not exported, but the virtual function it mirrors is reachable through
    /// the vtable, so the shim calls that spelling and lets dispatch do the rest.
    /// </summary>
    public string? CallAsMemberName { get; set; }

    /// <summary>
    /// Replaces the call the shim would make. For a member that links through the runtime
    /// import library but has no matching export in the shipped runtime, the header body is
    /// the only route: it names public fields and inline constructors and takes no symbol.
    /// Placeholders: <c>{self}</c> for the receiver expression, and the parameter names the
    /// emitter already chose.
    /// </summary>
    public string? BodyOverride { get; set; }
    public string CSharpMemberName { get; set; } = "";
    public AbiKind ReturnKind { get; init; }
    public string NativeReturnType { get; init; } = "";
    public string? ReturnWrapperType { get; init; }
    public bool ReturnOwned { get; init; }
    public bool ReturnBorrowed =>
        ReturnKind == AbiKind.Opaque && ReturnWrapperType is not null && !ReturnOwned;
    public bool ReturnUniquePtr { get; init; }
    public bool ReturnOptional { get; init; }
    /// <summary>
    /// The optional is returned through a top-level pointer (<c>std::optional&lt;T&gt; *</c>)
    /// rather than as a value or reference; the emitter has to guard the pointer and
    /// dereference it before the optional itself.
    /// </summary>
    public bool ReturnOptionalPointer { get; init; }
    public bool ReturnArray { get; init; }
    public bool ReturnSpan { get; init; }
    public AbiKind ArrayElementKind { get; init; }
    public string? ArrayElementType { get; init; }
    public SharedWrapperKind ArrayElementSharedWrapper { get; init; }
    public ArrayElementOwnership ArrayElementOwnership { get; init; }
    public string? ArrayElementWrapperType { get; init; }
    public string? ArrayElementNativeType { get; init; }
    public SharedWrapperKind SharedWrapper { get; init; }

    /// <summary>
    /// The result is a game reference (<c>OwnerPtr</c>/<c>WeakRef</c>/<c>StackRefResult</c>)
    /// over <c>EntityContext</c>. Those specializations store an <c>optional</c>-based
    /// storage record rather than a <c>shared_ptr</c>, so the shim binds the record itself
    /// instead of reading a control block. <see cref="ReturnGameRefType"/> is its spelling.
    /// </summary>
    public bool ReturnGameRef { get; init; }

    /// <summary>The game-reference spelling of a <see cref="ReturnGameRef"/> result.</summary>
    public string? ReturnGameRefType { get; init; }
    public AbiKind MapKeyKind { get; init; }
    public AbiKind MapValueKind { get; init; }
    public string? MapValueWrapperType { get; init; }
    public ArrayElementOwnership MapValueOwnership { get; init; }
    public string? MapValueNativeType { get; init; }
    public bool ReturnNullable { get; init; }
    public string? ReturnDeclarationId { get; init; }
    public bool ReturnRequiresCopy { get; init; }

    /// <summary>True when a by-value record return can be read from the register result.</summary>
    public bool ReturnTriviallyCopyable { get; init; }

    /// <summary>True when the return is `std::optional` over a trivially copyable record.</summary>
    public bool ReturnOptionalRecord { get; init; }

    /// <summary>
    /// True when the optional payload is not trivially copyable; the shim copies it out with
    /// its copy constructor and destroys the in-place original with its destructor.
    /// </summary>
    public bool ReturnOptionalRecordNeedsCopy { get; init; }

    /// <summary>Absolute bit offset for symbol-dispatched field accessors.</summary>
    public long? FieldBitOffset { get; init; }

    /// <summary>
    /// True when the accessor is a member function rather than a field, so the shim has
    /// to spell the call (<c>self-&gt;name()</c>) instead of <c>self-&gt;name</c>.
    /// </summary>
    public bool AccessorIsCall { get; init; }

    /// <summary>Set for a bitfield; the accessor reads or writes this many bits.</summary>
    public int? FieldBitWidth { get; init; }

    /// <summary>True when a field getter returns the address of the field storage.</summary>
    public bool FieldAddress { get; init; }

    /// <summary>Bit width when the member is a std::bitset field accessed as an integer.</summary>
    public bool IsBitset { get; init; }
    public int BitsetBits { get; init; }

    public bool CreateViaBorrowedHolder { get; init; }
    public bool TemplateCopyConstruction { get; set; }

    /// <summary>
    /// The payload a template copy construction copies. TypedStorageImpl's own copy constructor
    /// is declared whatever the payload is, so the shim has to test the payload, not the class.
    /// </summary>
    public string? TemplateCopyPayload { get; set; }
    public bool DestroyViaBorrowedHolder { get; init; }

    /// <summary>
    /// True when the class stores string_view/reference fields; symbol dispatch keeps the
    /// constructor's strings alive in a registered holder until the object is destroyed.
    /// </summary>
    public bool BorrowedStrings { get; init; }
    public bool ReturnExpected { get; init; }
    public string? ExpectedErrorType { get; init; }
    public bool NeedsPresenceFlag => ReturnOptional || ReturnExpected;
    public List<AbiParameter> Parameters { get; init; } = [];

    /// <summary>
    /// True when the native call returns void but rewrites a std::string argument in place;
    /// the shim reports that text as the call result instead.
    /// </summary>
    public bool MutableStringOut { get; init; }

    /// <summary>
    /// True when the native return keeps its own value, so the rewritten string argument
    /// travels through an extra trailing <c>HosihikariStringView*</c> out parameter.
    /// </summary>
    public bool MutableStringOutRef { get; init; }
    public bool Static { get; init; }

    /// <summary>
    /// The member's body is an inline definition in the headers, so the shim calls it
    /// directly instead of resolving a game symbol. Inline bodies in a template class are
    /// the only way to reach those members: the carrier never instantiates or exports them.
    /// </summary>
    public bool InlineBody { get; init; }

    /// <summary>
    /// The return is <c>Core::PathBuffer&lt;std::string&gt;</c>. Its layout and its return ABI
    /// match <c>std::string</c>, but the class only forward-declares its members here, so the
    /// shim has to name the caller-side type after both.
    /// </summary>
    public bool ReturnPathBuffer { get; init; }

    /// <summary>
    /// The member is const, so <c>hs_self</c> is cast to a const pointer. A const overload of
    /// an inline template member otherwise resolves against the non-const object.
    /// </summary>
    public bool SelfConst { get; init; }

    /// <summary>
    /// The member is declared with an <c>&amp;&amp;</c> qualifier, so the shim has to call it on
    /// an rvalue even though the wrapper keeps calling the same object.
    /// </summary>
    public bool RvalueQualified { get; init; }

    /// <summary>
    /// An event id taken from the type name rather than <c>getEventId&lt;T&gt;</c>, which
    /// static-asserts that the type is final. Only an abstract event base lands here.
    /// </summary>
    public bool EventIdUsesTypeName { get; init; }
    public VariantAbiInfo? VariantInfo { get; init; }
    public VariantOp VariantOp { get; init; }
    public VariantAlternative? VariantAlternative { get; init; }
    public TimeConversion TimeConversion { get; init; }
    public string? TimeClockType { get; init; }
    public string? TimeDurationType { get; init; }
    public SpecialValueKind SpecialValue { get; init; }
    public string? SpecialValueType { get; init; }
    public CallableAbiInfo? CallableInfo { get; init; }
    public CallableOp CallableOp { get; init; }
}

internal enum CallableOp
{
    None,
    Invoke,
}

internal sealed class CallableAbiInfo
{
    public string NativeType { get; init; } = "";
    public string Surface { get; init; } = "";
    public string ClassName { get; init; } = "";
    public string NamespaceName =>
        $"Hosihikari.Binding.{TypeNames.SurfaceNamespace(Surface)}.Interop";
    public string WrapperType => "global::" + NamespaceName + "." + ClassName;
    public AbiCallback Signature { get; init; } = new();
    public AbiFunction? InvokeFunction { get; set; }
    public AbiFunction? DestroyFunction { get; set; }
}

internal sealed class CallableRegistry
{
    private readonly Dictionary<(string Surface, string Type), CallableAbiInfo> _byKey = [];

    public IEnumerable<CallableAbiInfo> All => _byKey.Values;

    public bool TryGet(string surface, string type, out CallableAbiInfo info) =>
        _byKey.TryGetValue((surface, type), out info!);

    public void Add(CallableAbiInfo info) => _byKey[(info.Surface, info.NativeType)] = info;
}

internal sealed class VariantRegistry
{
    private readonly Dictionary<(string Surface, string Type), VariantAbiInfo> _byKey = [];

    public IEnumerable<VariantAbiInfo> All => _byKey.Values;

    public bool TryGet(string surface, string type, out VariantAbiInfo info) =>
        _byKey.TryGetValue((surface, type), out info!);

    public void Add(VariantAbiInfo info) => _byKey[(info.Surface, info.NativeType)] = info;
}

/// <summary>
/// A public free function that stays in the surface but whose signature the emitter cannot
/// map. The interop emits it as a reasoned stub so the gap is visible at the call site.
/// </summary>
internal sealed class AbiFunctionStub
{
    public string Surface { get; init; } = "";
    public string NamespaceName { get; init; } = "";
    public string ClassName { get; init; } = "";
    public string CSharpMemberName { get; init; } = "";
    public string ReturnType { get; init; } = "void";
    public IReadOnlyList<ParameterInfo> Parameters { get; init; } = [];
    public string Reason { get; init; } = "";
}

internal sealed class AbiPlan
{
    private static readonly string[] CallbackTypePrefixes =
    [
        "std::function<",
        "brstd::move_only_function<",
        "brstd::function_ref<",
    ];

    private AbiPlan(
        IReadOnlyList<AbiFunction> functions,
        IReadOnlyDictionary<string, IReadOnlyList<AbiFunction>> includesBySurface,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        bool linkCarrier,
        bool llAllocator,
        bool virtualDispatch,
        bool symbolDispatch,
        IReadOnlyDictionary<string, string> skipReasons,
        IReadOnlyDictionary<string, IReadOnlyList<MemberRecord>> syntheticMembers,
        IReadOnlyList<VariantAbiInfo> usedVariants,
        IReadOnlyList<CallableAbiInfo> usedCallables,
        IReadOnlyList<AbiFunctionStub> functionStubs
    )
    {
        Functions = functions;
        IncludesBySurface = includesBySurface;
        FunctionStubs = functionStubs;
        SyntheticMembers = syntheticMembers;
        DeclarationNames = declarationNames;
        LinkCarrier = linkCarrier;
        LlAllocator = llAllocator;
        VirtualDispatch = virtualDispatch;
        SymbolDispatch = symbolDispatch;
        SkipReasons = skipReasons;
        UsedVariants = usedVariants;
        UsedCallables = usedCallables;
        CreateByMember = functions
            .Where(function =>
                function.Kind == AbiFunctionKind.Create && function.MemberId is not null
            )
            .ToDictionary(function => function.MemberId!, StringComparer.Ordinal);
        GetByMember = functions
            .Where(function =>
                function.Kind == AbiFunctionKind.Get && function.MemberId is not null
            )
            .ToDictionary(function => function.MemberId!, StringComparer.Ordinal);
        SetByMember = functions
            .Where(function =>
                function.Kind == AbiFunctionKind.Set && function.MemberId is not null
            )
            .ToDictionary(function => function.MemberId!, StringComparer.Ordinal);
        // Two overloads of the same accessor derive the same setter name; an ordinal keeps
        // the C# surface compiling. The functions are rewritten in place because the emit
        // reads them through FunctionsByDeclaration.
        StringSetters = functions
            .Where(function => function.Kind == AbiFunctionKind.StringSetter)
            .ToList();
        foreach (
            var group in StringSetters.GroupBy(
                function => function.DeclarationId,
                StringComparer.Ordinal
            )
        )
        {
            var ordinal = 0;
            foreach (
                var setter in group.OrderBy(function => function.MemberId, StringComparer.Ordinal)
            )
            {
                if (ordinal++ > 0)
                {
                    setter.CSharpMemberName +=
                        "_" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
            }
        }
        MethodByMember = functions
            .Where(function =>
                function.Kind == AbiFunctionKind.Method && function.MemberId is not null
            )
            .ToDictionary(function => function.MemberId!, StringComparer.Ordinal);
        DestroyByDeclaration = functions
            .Where(function => function.Kind == AbiFunctionKind.Destroy)
            .ToDictionary(function => function.DeclarationId, StringComparer.Ordinal);
        FunctionsByDeclaration = functions
            .GroupBy(function => function.DeclarationId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
    }

    public IReadOnlyList<AbiFunction> Functions { get; }

    /// <summary>
    /// The functions a surface's include set is derived from: everything the plan built,
    /// including the entries filtered out of <see cref="Functions"/>. An exclusion must not
    /// remove the header it named, because carrier headers complete types only through their
    /// own inclusion order.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<AbiFunction>> IncludesBySurface { get; }
    public IReadOnlyList<AbiFunctionStub> FunctionStubs { get; }
    public IReadOnlyDictionary<string, DeclarationName> DeclarationNames { get; }
    public bool LinkCarrier { get; }
    public bool LlAllocator { get; }
    public bool VirtualDispatch { get; }
    public bool SymbolDispatch { get; }
    public IReadOnlyDictionary<string, string> SkipReasons { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<MemberRecord>> SyntheticMembers { get; }
    public IReadOnlyList<VariantAbiInfo> UsedVariants { get; }
    public IReadOnlyList<CallableAbiInfo> UsedCallables { get; }

    public bool TryGetSkipReason(string memberId, out string reason) =>
        SkipReasons.TryGetValue(memberId, out reason!);

    public IReadOnlyDictionary<string, AbiFunction> CreateByMember { get; }
    public IReadOnlyDictionary<string, AbiFunction> GetByMember { get; }
    public IReadOnlyDictionary<string, AbiFunction> SetByMember { get; }
    public IReadOnlyDictionary<string, AbiFunction> MethodByMember { get; }
    public IReadOnlyDictionary<string, AbiFunction> DestroyByDeclaration { get; }
    public IReadOnlyDictionary<string, List<AbiFunction>> FunctionsByDeclaration { get; }

    /// <summary>Companion setters for members that return a mutable string reference.</summary>
    public IReadOnlyList<AbiFunction> StringSetters { get; }

    public static AbiPlan Empty { get; } =
        new(
            [],
            new Dictionary<string, IReadOnlyList<AbiFunction>>(StringComparer.Ordinal),
            new Dictionary<string, DeclarationName>(StringComparer.Ordinal),
            false,
            false,
            false,
            false,
            new Dictionary<string, string>(StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<MemberRecord>>(StringComparer.Ordinal),
            [],
            [],
            []
        );

    public IEnumerable<AbiFunction> FunctionsForSurface(string surface) =>
        Functions.Where(function =>
            string.Equals(function.Surface, surface, StringComparison.Ordinal)
        );

    public bool HasMemberFunction(string memberId) =>
        CreateByMember.ContainsKey(memberId)
        || GetByMember.ContainsKey(memberId)
        || SetByMember.ContainsKey(memberId)
        || MethodByMember.ContainsKey(memberId);

    public static AbiPlan Build(
        IReadOnlyList<IrRecord> records,
        string? nativeRoot,
        bool linkCarrier = false,
        bool llAllocator = false,
        bool virtualDispatch = false,
        bool symbolDispatch = false
    )
    {
        if (
            !symbolDispatch
            && (string.IsNullOrWhiteSpace(nativeRoot) || !Directory.Exists(nativeRoot))
        )
        {
            return Empty;
        }

        var allClassDeclarations = records
            .OfType<DeclarationRecord>()
            .Where(declaration => declaration.Kind is "class" or "struct" or "union")
            .OrderBy(declaration => declaration.Id, StringComparer.Ordinal)
            .ToList();
        var declarationNames = CSharpNaming.BuildDeclarationNames(allClassDeclarations);
        var publicDeclarationsByQualifiedName = allClassDeclarations
            .Where(declaration => declaration.Access == "public")
            .GroupBy(declaration => declaration.QualifiedName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var allDeclarationsByQualifiedName = records
            .OfType<DeclarationRecord>()
            .GroupBy(declaration => declaration.QualifiedName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var abstractDeclarationIds = records
            .OfType<MemberRecord>()
            .Where(member => member.Pure)
            .Select(member => member.DeclarationId)
            .ToHashSet(StringComparer.Ordinal);
        var enumUnderlyingByName = records
            .OfType<DeclarationRecord>()
            .Where(declaration =>
                declaration.Kind == "enum" && !string.IsNullOrWhiteSpace(declaration.UnderlyingType)
            )
            .GroupBy(declaration => declaration.QualifiedName, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.First().UnderlyingType!,
                StringComparer.Ordinal
            );

        var membersByDeclaration = records
            .OfType<MemberRecord>()
            .GroupBy(member => member.DeclarationId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .GroupBy(member => member.Id, StringComparer.Ordinal)
                        .Select(byId => byId.First())
                        .OrderBy(member => member.Id, StringComparer.Ordinal)
                        .ToList(),
                StringComparer.Ordinal
            );

        // `ParamStorageType` is an `Optional<variant<...>>` whose typed readers are member
        // templates, so they never appear in the IR and a caller is left holding an untyped
        // variant address. Synthesise one plain member per useful index; the emitter calls the
        // template under the member's own name (see ParamStorageIndices). They are inline
        // because the template body is in the header.
        if (
            records
                .OfType<DeclarationRecord>()
                .FirstOrDefault(declaration =>
                    declaration.QualifiedName == "ll::command::ParamStorageType"
                ) is { } paramStorage
        )
        {
            if (!membersByDeclaration.TryGetValue(paramStorage.Id, out var storageMembers))
            {
                storageMembers = [];
                membersByDeclaration[paramStorage.Id] = storageMembers;
            }

            foreach (var (memberName, _, memberType) in ParamStorageIndices)
            {
                storageMembers.Add(
                    new MemberRecord
                    {
                        Id = $"synthetic:{paramStorage.Id}:{memberName}",
                        DeclarationId = paramStorage.Id,
                        Kind = "method",
                        Name = memberName,
                        Access = "public",
                        Inline = true,
                        Signature = new SignatureInfo
                        {
                            Canonical = $"{paramStorage.QualifiedName}::{memberName}",
                            ReturnType = memberType,
                            Const = true,
                        },
                    }
                );
            }
        }

        var symbolDestroyableDeclarationIds = symbolDispatch
            ? membersByDeclaration
                .Where(pair =>
                    pair.Value.Any(member =>
                        member.Kind == "destructor"
                        && member.Access == "public"
                        && (
                            !string.IsNullOrWhiteSpace(member.Symbol)
                            || member.Rva is not null
                            || member.Address is not null
                        )
                    )
                )
                .Select(pair => pair.Key)
                .ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        var layoutDeclarationIds = records
            .OfType<VariantRecord>()
            .Where(variant => variant.Layout is { Size: > 0 })
            .Select(variant => variant.DeclarationId)
            .ToHashSet(StringComparer.Ordinal);
        var layoutByDeclarationId = records
            .OfType<VariantRecord>()
            .Where(variant => variant.Layout is { Size: > 0 })
            .GroupBy(variant => variant.DeclarationId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.First().Layout!,
                StringComparer.Ordinal
            );
        var basesByDeclarationForFields = records
            .OfType<VariantRecord>()
            .GroupBy(variant => variant.DeclarationId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .SelectMany(variant =>
                            variant.Bases.Count > 0 ? variant.Bases : variant.Layout?.Bases ?? []
                        )
                        .Where(baseInfo => baseInfo.Access == "public" && !baseInfo.Virtual)
                        .GroupBy(baseInfo => baseInfo.DeclarationId, StringComparer.Ordinal)
                        .Select(byId => byId.First())
                        .ToList(),
                StringComparer.Ordinal
            );
        var syntheticMembers = new Dictionary<string, List<MemberRecord>>(StringComparer.Ordinal);
        // `ParamStorageType` is an `Optional<variant<...>>` whose typed readers are member
        // templates, so they never appear in the IR and a caller is left holding an untyped
        // variant address. Synthesise one plain member per useful index; the emitter calls the
        // template under the member's own name (see ParamStorageIndices). They are inline
        // because the template body is in the header.
        if (
            records
                .OfType<DeclarationRecord>()
                .FirstOrDefault(declaration =>
                    declaration.QualifiedName == "ll::command::ParamStorageType"
                ) is { } storageDeclaration
        )
        {
            var storageMembers = new List<MemberRecord>();
            syntheticMembers[storageDeclaration.Id] = storageMembers;
            foreach (var (memberName, _, memberType) in ParamStorageIndices)
            {
                storageMembers.Add(
                    new MemberRecord
                    {
                        Id = $"synthetic:{storageDeclaration.Id}:{memberName}",
                        DeclarationId = storageDeclaration.Id,
                        Kind = "method",
                        Name = memberName,
                        Access = "public",
                        Inline = true,
                        Signature = new SignatureInfo
                        {
                            Canonical = $"{storageDeclaration.QualifiedName}::{memberName}",
                            ReturnType = memberType,
                            Const = true,
                        },
                    }
                );
            }
        }
        var symbolByValueReturns = new Dictionary<string, DeclarationRecord>(
            StringComparer.Ordinal
        );
        var symbolByValueCopyRequired = new Dictionary<string, bool>(StringComparer.Ordinal);
        var symbolVectorElements = new Dictionary<string, DeclarationRecord>(
            StringComparer.Ordinal
        );
        var symbolOptionalRecords = new Dictionary<string, DeclarationRecord>(
            StringComparer.Ordinal
        );
        if (symbolDispatch)
        {
            foreach (var candidate in publicDeclarationsByQualifiedName.Values)
            {
                if (
                    candidate.Kind is not ("class" or "struct" or "union")
                    || !layoutByDeclarationId.TryGetValue(candidate.Id, out var layout)
                    || layout.Size <= 0
                    || candidate.Abstract
                )
                {
                    continue;
                }

                var candidateMembers = membersByDeclaration.TryGetValue(candidate.Id, out var value)
                    ? value
                    : [];

                // The generated headers carry some templates as empty shells whose real
                // layout only exists in the game binary. A by-value result sized from such
                // a shell would be too small, so a template may only carry one when its
                // header proves the layout with a data member or a base record.
                if (
                    candidate.Template is not null
                    && !candidateMembers.Any(member => member.Kind == "field")
                    && layout.Bases.Count == 0
                )
                {
                    continue;
                }

                var hasVirtual = candidateMembers.Any(member => member.Virtual);
                if (candidate.TriviallyDestructible)
                {
                    if (candidate.TriviallyCopyable)
                    {
                        // Trivial records use the register path when small and the memory path
                        // otherwise.
                        if (
                            hasVirtual
                            || (layout.Size <= 8 && layout.Size is not (1 or 2 or 4 or 8))
                        )
                        {
                            continue;
                        }
                    }
                    else if (hasVirtual)
                    {
                        // A user-provided copy constructor makes the record non-trivial for
                        // calls, so it always uses the memory convention.
                        continue;
                    }
                }
                else
                {
                    // Direct heap sret constructs the result in the caller-provided buffer,
                    // so only the destructor symbol is required to release it.
                    var destructor = candidateMembers.FirstOrDefault(member =>
                        member.Kind == "destructor"
                        && member.Access == "public"
                        && HasSymbolAddress(member)
                    );
                    if (destructor is null)
                    {
                        continue;
                    }
                }

                symbolByValueReturns[candidate.QualifiedName] = candidate;
                symbolByValueCopyRequired[candidate.QualifiedName] =
                    !candidate.TriviallyDestructible;
            }

            // Clang prints a template type without its defaulted trailing arguments, so a
            // signature says Bedrock::Result<void> while the dependency record is
            // Bedrock::Result<void, std::error_code>. Bind the short spelling to the same
            // record so by-value returns and parameters reach its layout and destructor.
            foreach (var (qualifiedName, declaration) in symbolByValueReturns.ToList())
            {
                var shortName = ShortDefaultedResultSpelling(qualifiedName);
                if (shortName is not null)
                {
                    symbolByValueReturns.TryAdd(shortName, declaration);
                    symbolByValueCopyRequired.TryAdd(
                        shortName,
                        symbolByValueCopyRequired[qualifiedName]
                    );
                }
            }

            // Vector elements are copied as bytes and released without running a destructor.
            // A user-provided copy constructor such as AABB's is compatible with that rule as
            // long as the record's storage is trivially destructible.
            foreach (var candidate in publicDeclarationsByQualifiedName.Values)
            {
                if (
                    candidate.Kind is not ("class" or "struct" or "union")
                    || candidate.Abstract
                    || !candidate.TriviallyDestructible
                    || !layoutByDeclarationId.TryGetValue(candidate.Id, out var vectorLayout)
                    || vectorLayout.Size <= 0
                )
                {
                    continue;
                }

                symbolVectorElements[candidate.QualifiedName] = candidate;
            }

            // Optional payloads are byte-copied into a layout-compatible blob, so the record
            // must be trivially copyable for the optional to keep the trivial call ABI.
            foreach (var candidate in publicDeclarationsByQualifiedName.Values)
            {
                if (
                    candidate.Kind is not ("class" or "struct" or "union")
                    || candidate.Abstract
                    || !candidate.TriviallyCopyable
                    || !layoutByDeclarationId.TryGetValue(candidate.Id, out var optionalLayout)
                    || optionalLayout.Size <= 0
                )
                {
                    continue;
                }

                symbolOptionalRecords[candidate.QualifiedName] = candidate;
            }
        }

        // A member that carries only a mangled name is still reachable: the carrier
        // resolves it by name at run time.
        static bool HasSymbolAddress(MemberRecord member) =>
            !string.IsNullOrWhiteSpace(member.Symbol)
            || member.Address is not null
            || member.Rva is not null
            || !string.IsNullOrWhiteSpace(member.MangledName);

        static bool HasDispatchEntry(MemberRecord member) =>
            HasSymbolAddress(member) || (member.Virtual && member.VTableIndex is not null);

        var skipReasons = new Dictionary<string, string>(StringComparer.Ordinal);
        var declarations = new List<DeclarationRecord>();
        var byValueReturnNames = records
            .OfType<MemberRecord>()
            .Where(member => member.Signature is not null)
            .Select(member => NormalizeTypeName(member.Signature!.ReturnType))
            .ToHashSet(StringComparer.Ordinal);
        foreach (
            var declaration in allClassDeclarations.Where(declaration =>
                declaration.Access == "public"
            )
        )
        {
            string? declarationReason = null;
            if (symbolDispatch)
            {
                // A template specialization that is returned by value keeps the declaration so
                // the shim can size its result buffer and emit the destroy entry; its members
                // still go through the ordinary member rules. The signature may print the
                // short Bedrock::Result<T> spelling while the declaration carries the
                // defaulted error argument, so both spellings are accepted. The header must
                // prove the layout; a reconstructed shell would size the buffer wrongly.
                var templateLayoutProven =
                    declaration.Template is null
                    || (
                        layoutByDeclarationId.TryGetValue(declaration.Id, out var templateLayout)
                        && (
                            templateLayout.Bases.Count > 0
                            || (
                                membersByDeclaration.TryGetValue(
                                    declaration.Id,
                                    out var templateMembers
                                ) && templateMembers.Any(member => member.Kind == "field")
                            )
                        )
                    );
                var byValueReturnTemplate =
                    declaration.Template is not null
                    && templateLayoutProven
                    && (
                        byValueReturnNames.Contains(declaration.QualifiedName)
                        || (
                            ShortDefaultedResultSpelling(declaration.QualifiedName)
                                is { } shortResultName
                            && byValueReturnNames.Contains(shortResultName)
                        )
                    );
                // A template instance whose members are all inline bodies needs no symbol: the
                // shim includes the header and calls them directly. Keep the declaration so
                // those members are planned; the ones without a body still fall out below.
                var inlineBodyTemplate =
                    declaration.Template is not null
                    && membersByDeclaration.TryGetValue(declaration.Id, out var templateMemberList)
                    && templateMemberList.Any(member =>
                        member.Access == "public"
                        && member.Inline
                        && (member.Defined || IsPatternCallable(member))
                    );
                if (
                    declaration.Template is not null
                    && !byValueReturnTemplate
                    && !inlineBodyTemplate
                )
                {
                    declarationReason = "template classes are not supported by symbol dispatch";
                }
                else if (!IsValidCppQualifiedName(declaration.QualifiedName))
                {
                    declarationReason = "the native name is not a valid C++ qualified name";
                }
                else if (HasMsvcInternalTypeName(declaration.QualifiedName))
                {
                    declarationReason =
                        "the native name uses implementation-specific standard library types";
                }
            }
            else if (!linkCarrier && !virtualDispatch && declaration.Template is not null)
            {
                declarationReason = "template instances require --link-carrier";
            }
            else if (!IsValidCppQualifiedName(declaration.QualifiedName))
            {
                declarationReason = "the native name is not a valid C++ qualified name";
            }
            else if (HasMsvcInternalTypeName(declaration.QualifiedName))
            {
                declarationReason =
                    "the native name uses implementation-specific standard library types";
            }
            else if (
                declaration.Template is not null
                && (
                    (linkCarrier || virtualDispatch)
                        ? HasInaccessibleTemplateArgument(declaration)
                            || HasBareIncompleteTemplateArgument(declaration)
                        : !AreTemplateArgumentsUsable(declaration, allDeclarationsByQualifiedName)
                )
            )
            {
                declarationReason = "the template arguments are inaccessible or incomplete";
            }
            else if (declaration.Source is null)
            {
                declarationReason = "the source location is unavailable";
            }
            else if (!IsNativeSourceAvailable(nativeRoot, declaration.Source.File))
            {
                declarationReason = "the source file is unavailable in the native root";
            }

            if (declarationReason is null)
            {
                declarations.Add(declaration);
                continue;
            }

            if (membersByDeclaration.TryGetValue(declaration.Id, out var declarationMembers))
            {
                foreach (
                    var member in declarationMembers.Where(member => member.Access == "public")
                )
                {
                    skipReasons[member.Id] = declarationReason;
                }
            }
        }

        var allDeclarationsById = records
            .OfType<DeclarationRecord>()
            .GroupBy(declaration => declaration.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var basesByDeclaration = records
            .OfType<VariantRecord>()
            .GroupBy(variant => variant.DeclarationId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .SelectMany(variant => variant.Layout?.Bases ?? [])
                        .Select(baseInfo => baseInfo.DeclarationId)
                        .Distinct(StringComparer.Ordinal)
                        .ToList(),
                StringComparer.Ordinal
            );
        var publicBaseInfosByDeclaration = records
            .OfType<VariantRecord>()
            .GroupBy(variant => variant.DeclarationId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .SelectMany(variant => variant.Layout?.Bases ?? [])
                        .Where(baseInfo => baseInfo.Access == "public")
                        .GroupBy(baseInfo => baseInfo.DeclarationId)
                        .Select(byId => byId.First())
                        .ToList(),
                StringComparer.Ordinal
            );
        var polymorphicDeclarationIds = records
            .OfType<MemberRecord>()
            .Where(member => member.Virtual || member.Pure)
            .Select(member => member.DeclarationId)
            .ToHashSet(StringComparer.Ordinal);
        var linkSafeMemo = new Dictionary<string, bool>(StringComparer.Ordinal);

        bool IsLinkSafe(string declarationId)
        {
            if (linkSafeMemo.TryGetValue(declarationId, out var cached))
            {
                return cached;
            }

            if (!allDeclarationsById.ContainsKey(declarationId))
            {
                linkSafeMemo[declarationId] = false;
                return false;
            }

            // Break inheritance cycles conservatively.
            linkSafeMemo[declarationId] = false;

            if (
                membersByDeclaration.TryGetValue(declarationId, out var members)
                && members.Any(member =>
                    (member.Kind is "method" or "operator" or "constructor" or "destructor")
                    && !member.Inline
                )
            )
            {
                return false;
            }

            if (basesByDeclaration.TryGetValue(declarationId, out var bases))
            {
                foreach (var baseId in bases)
                {
                    if (!IsLinkSafe(baseId))
                    {
                        return false;
                    }
                }
            }

            linkSafeMemo[declarationId] = true;
            return true;
        }

        // A class destroyed through a member reaches that member's destructor, exported or not.
        // A storage specialization stores raw bytes, so the field says `std::byte[64]` and only
        // the template argument names what actually lives there.
        bool MemberDestructorUnexported(
            DeclarationRecord declaration,
            List<MemberRecord> declarationMembers
        ) =>
            declarationMembers.Any(member =>
                member.Kind == "field"
                && member.Type is { } type
                && SpellingsInside(type.Canonical).Any(spelling =>
                    IsUnexported(spelling, "~" + LeafName(spelling), declaration.Surface)
                )
            )
            || (declaration.Template?.Arguments ?? []).Any(argument =>
                SpellingsInside(argument.Value).Any(spelling =>
                    IsUnexported(spelling, "~" + LeafName(spelling), declaration.Surface)
                )
            );

        bool IsDestructorUsable(
            DeclarationRecord declaration,
            List<MemberRecord> declarationMembers
        )
        {
            var destructor = declarationMembers.FirstOrDefault(member =>
                member.Kind == "destructor"
            );
            if (symbolDispatch)
            {
                return destructor is null
                    || (
                        destructor.Access == "public"
                        && HasSymbolAddress(destructor)
                        && !HasUnavailableAnnotation(destructor)
                    );
            }

            var hasOutOfLineMethod = declarationMembers.Any(member =>
                (member.Kind is "method" or "operator" or "constructor" or "destructor")
                && !member.Inline
            );
            // A class with no declared destructor still gets an implicit one, and `delete`
            // expands it over the members. A by-value member whose own destructor is not
            // exported makes that expansion fail, which the class's own presence in the list
            // cannot express.
            var memberDestructorUnexported = MemberDestructorUnexported(declaration, declarationMembers);
            return linkCarrier
                    ? !memberDestructorUnexported
                        && (
                            destructor is null
                            || (
                                destructor.Access == "public"
                                && HasExportedSymbol(declaration, destructor)
                                && (declaration.Template is null || destructor.Defined)
                            )
                        )
                : destructor is null ? !hasOutOfLineMethod
                : destructor.Access == "public" && destructor.Inline && !hasOutOfLineMethod;
        }

        bool HasImplicitSpecializationMembers(
            DeclarationRecord declaration,
            List<MemberRecord> declarationMembers
        ) =>
            declarationMembers.Any(member =>
                (
                    member.Signature?.Canonical.StartsWith(
                        declaration.QualifiedName + "<",
                        StringComparison.Ordinal
                    ) ?? false
                ) || member.Id.Contains(declaration.QualifiedName + "<", StringComparison.Ordinal)
            );

        bool CanDeleteImplicitDestructor(
            DeclarationRecord declaration,
            List<MemberRecord> declarationMembers,
            out bool explicitDestructor
        )
        {
            explicitDestructor = false;
            var destructor = declarationMembers.FirstOrDefault(member =>
                member.Kind == "destructor"
            );
            if (symbolDispatch)
            {
                explicitDestructor =
                    destructor is not null
                    && destructor.Access == "public"
                    && HasSymbolAddress(destructor)
                    && !HasUnavailableAnnotation(destructor);
                return destructor is null || explicitDestructor;
            }

            if (destructor is not null)
            {
                // A declared destructor can be exported and still pull an unexported member
                // destructor through its own body.
                explicitDestructor =
                    destructor.Access == "public"
                    && (
                        linkCarrier ? HasExportedSymbol(declaration, destructor) : destructor.Inline
                    )
                    && (declaration.Template is null || destructor.Defined)
                    && !MemberDestructorUnexported(declaration, declarationMembers);
                return explicitDestructor;
            }

            // An implicit destructor is instantiated at the delete site. Member smart pointers
            // to incomplete implementation types make that instantiation ill-formed.
            if (
                declarationMembers.Any(member =>
                    member.Kind == "field"
                    && member.Type is not null
                    && member.Type.Canonical.StartsWith(
                        "std::unique_ptr<",
                        StringComparison.Ordinal
                    )
                )
            )
            {
                return false;
            }

            // Same shape, different cause: a class whose member destructor is unexported cannot
            // be deleted either, whatever its own destructor looks like.
            if (MemberDestructorUnexported(declaration, declarationMembers))
            {
                return false;
            }

            var constructors = declarationMembers
                .Where(member => member.Kind == "constructor")
                .ToList();
            return constructors.Count == 0 || constructors.Any(member => member.Access == "public");
        }

        var allowOwnedByValue = linkCarrier || virtualDispatch;
        var uniquePtrOwnedDeclarationIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in records.OfType<MemberRecord>())
        {
            if (member.Signature is null)
            {
                continue;
            }

            var returnType = member.Signature.ReturnType;
            string uniquePointee;
            if (TryParseUniquePtr(returnType, out var directPointee))
            {
                uniquePointee = directPointee;
            }
            else if (
                TryParseVector(returnType, out var vectorElement)
                && TryParseUniquePtr(vectorElement, out var nestedPointee)
            )
            {
                uniquePointee = nestedPointee;
            }
            else
            {
                continue;
            }

            if (
                !allDeclarationsByQualifiedName.TryGetValue(
                    uniquePointee,
                    out var uniqueDeclaration
                )
                || uniqueDeclaration.Access != "public"
            )
            {
                continue;
            }

            uniquePtrOwnedDeclarationIds.Add(uniqueDeclaration.Id);
        }

        // A variant alternative can be a class whose members are all inherited (for example
        // StepSlider, which re-exports Dropdown through `using Dropdown::Dropdown;`). The IR
        // records no members for it, but a copy made by the variant wrapper still needs a
        // destroy function. Limit this path to memberless classes that actually appear as
        // variant alternatives so unrelated declarations stay untouched.
        var memberlessVariantAlternativeIds = allowOwnedByValue
            ? CollectMemberlessVariantAlternatives(
                records,
                membersByDeclaration,
                publicDeclarationsByQualifiedName
            )
            : new HashSet<string>(StringComparer.Ordinal);
        var destroyableDeclarationIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declaration in allowOwnedByValue ? declarations : [])
        {
            if (!membersByDeclaration.TryGetValue(declaration.Id, out var declarationMembers))
            {
                if (!memberlessVariantAlternativeIds.Contains(declaration.Id))
                {
                    continue;
                }

                declarationMembers = [];
            }

            if (
                HasImplicitSpecializationMembers(declaration, declarationMembers)
                || !(linkCarrier || virtualDispatch || IsLinkSafe(declaration.Id))
                || (declaration.Abstract && !uniquePtrOwnedDeclarationIds.Contains(declaration.Id))
                || !CanDeleteImplicitDestructor(declaration, declarationMembers, out _)
            )
            {
                continue;
            }

            destroyableDeclarationIds.Add(declaration.Id);
        }

        var variants = BuildVariantRegistry(
            records,
            publicDeclarationsByQualifiedName,
            declarationNames,
            destroyableDeclarationIds,
            enumUnderlyingByName,
            allowOwnedByValue
        );
        var callables = BuildCallableRegistry(records, enumUnderlyingByName);

        var functions = new List<AbiFunction>();
        var uncastableDeclarationIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declaration in declarations)
        {
            if (!membersByDeclaration.TryGetValue(declaration.Id, out var declarationMembers))
            {
                // Header-derived dependency records carry no members. A by-value eligible
                // record still needs its destroy entry because returned copies are owned.
                if (
                    !destroyableDeclarationIds.Contains(declaration.Id)
                    && !(
                        symbolDispatch
                        && symbolByValueReturns.ContainsKey(declaration.QualifiedName)
                    )
                )
                {
                    continue;
                }

                declarationMembers = [];
            }

            // A primary-template record can carry the members of an implicit specialization.
            // Its native name would then be incomplete (no template arguments), so it is not a
            // safe C++ type for the shim until the IR distinguishes the two.
            if (HasImplicitSpecializationMembers(declaration, declarationMembers))
            {
                uncastableDeclarationIds.Add(declaration.Id);
                continue;
            }

            // An instantiation over void is the header's own holder for out-of-line member
            // bodies; no object of it exists, and naming it in the shim only produces casts
            // the class hierarchy rejects.
            if (
                declaration.Template is not null
                && declaration.Template.Arguments.Any(argument =>
                    string.Equals(
                        NormalizeTypeName(argument.Value),
                        "void",
                        StringComparison.Ordinal
                    )
                )
            )
            {
                uncastableDeclarationIds.Add(declaration.Id);
                continue;
            }

            // A class that stores a string_view/reference field keeps pointers into its
            // constructor arguments. The shim backs those arguments with holder-owned strings
            // so the native object remains valid after the call.
            var ownsBorrowedString = declarationMembers.Any(member =>
                member.Kind == "field"
                && member.Type is not null
                && (
                    IsStringViewType(member.Type.Canonical)
                    || (
                        IsReferenceType(member.Type.Canonical)
                        && !IsRValueReference(member.Type.Canonical)
                        && IsStringType(member.Type.Canonical)
                    )
                )
            );
            var linkSafe =
                symbolDispatch || linkCarrier || virtualDispatch || IsLinkSafe(declaration.Id);
            var destructorUsable = IsDestructorUsable(declaration, declarationMembers);
            var hasPublicDestructor =
                linkSafe
                && (symbolDispatch || !virtualDispatch)
                && (!symbolDispatch || layoutDeclarationIds.Contains(declaration.Id))
                && CanDeleteImplicitDestructor(
                    declaration,
                    declarationMembers,
                    out var explicitDestructor
                )
                && explicitDestructor;
            var destructorAccessible = linkSafe && destructorUsable;
            var isAbstract = declaration.Abstract || declarationMembers.Any(member => member.Pure);
            var hasAbstractTemplateArgument =
                declaration.Template is not null
                && HasAbstractTemplateArgument(
                    declaration,
                    allDeclarationsByQualifiedName,
                    abstractDeclarationIds
                );
            var created = false;

            foreach (
                var constructor in declarationMembers.Where(member =>
                    member.Kind == "constructor"
                    && member.Access == "public"
                    && !member.Id.Contains("@support:", StringComparison.Ordinal)
                )
            )
            {
                string? reason = null;
                if (HasUnavailableAnnotation(constructor))
                {
                    reason = UnavailableMemberReason;
                }
                else if (IsUnexported(declaration.QualifiedName, "$ctor", declaration.Surface))
                {
                    // Constructors are named after the class in the IR, but the export list and
                    // lld spell them `$ctor`; the list key is the latter.
                    reason = UnexportedMemberReason;
                }
                else if (symbolDispatch)
                {
                    if (IsInlineBodyConstructor(declaration, constructor))
                    {
                        // Compiled from the header instead of a symbol; the layout is not
                        // needed because the constructor itself allocates.
                    }
                    else if (!HasSymbolAddress(constructor))
                    {
                        reason = "the constructor has no symbol in the IR";
                    }
                    else if (!layoutDeclarationIds.Contains(declaration.Id))
                    {
                        reason = "the class layout is unavailable";
                    }
                }
                else if (
                    !(
                        virtualDispatch ? constructor.Inline
                        : linkCarrier ? HasExportedSymbol(declaration, constructor)
                        : constructor.Inline
                    )
                )
                {
                    reason = virtualDispatch
                        ? "the constructor requires linking against the carrier"
                        : "the constructor is not exported by the carrier";
                }
                else if (
                    linkCarrier
                    && declaration.Template is not null
                    && constructor.Inline
                    && !constructor.Defined
                    && (!constructor.PatternDefined || IsMoveConstructor(constructor))
                )
                {
                    // The pattern body is enough for ordinary constructors and for a copy
                    // constructor, which only calls the payload's copy constructor. A move
                    // construction goes through std::move into the payload and needs its
                    // move constructor, which is often absent.
                    reason = constructor.PatternDefined
                        ? "template move constructors are not projected"
                        : "the template constructor has no visible definition";
                }
                else if (!virtualDispatch && constructor.Pure)
                {
                    reason = "the constructor is pure virtual";
                }
                else if (!destructorAccessible)
                {
                    reason = "the class has no accessible destructor";
                }
                else if (isAbstract)
                {
                    reason = "the class is abstract";
                }
                else if (hasAbstractTemplateArgument && !ownsBorrowedString)
                {
                    reason = "the class has an abstract template argument";
                }
                if (reason is not null)
                {
                    skipReasons[constructor.Id] = reason;
                    continue;
                }

                if (
                    !TryBuildCreate(
                        declaration,
                        constructor,
                        publicDeclarationsByQualifiedName,
                        declarationNames,
                        destroyableDeclarationIds,
                        ownsBorrowedString,
                        enumUnderlyingByName,
                        allowOwnedByValue,
                        symbolDispatch,
                        variants,
                        out var create,
                        out reason
                    )
                )
                {
                    skipReasons[constructor.Id] = reason ?? "the constructor cannot be projected";
                    continue;
                }

                if (
                    symbolDispatch
                    && !IsSymbolDispatchSupported(
                        create,
                        symbolByValueReturns,
                        symbolVectorElements,
                        symbolOptionalRecords,
                        out reason
                    )
                )
                {
                    skipReasons[constructor.Id] =
                        reason ?? "the constructor is not supported by symbol dispatch";
                    continue;
                }

                // A pattern-defined copy construction copies the payload in place, so it only
                // compiles where the payload is itself copyable. The IR does not record
                // copyability, so the shim guards the call at compile time instead.
                create.TemplateCopyConstruction =
                    linkCarrier
                    && declaration.Template is not null
                    && !constructor.Defined
                    && constructor.PatternDefined
                    && !IsMoveConstructor(constructor);
                if (create.TemplateCopyConstruction)
                {
                    create.TemplateCopyPayload = LastTemplateArgument(create.ClassCppName);
                }
                functions.Add(create);
                created = true;
            }

            var hasDestroy =
                created
                || (hasPublicDestructor && !virtualDispatch)
                || (allowOwnedByValue && destroyableDeclarationIds.Contains(declaration.Id))
                || (symbolDispatch && symbolByValueReturns.ContainsKey(declaration.QualifiedName));
            if (hasDestroy)
            {
                functions.Add(BuildDestroy(declaration, declarationNames, ownsBorrowedString));
            }
            else
            {
                var destructor = declarationMembers.FirstOrDefault(member =>
                    member.Kind == "destructor" && member.Access == "public"
                );
                if (destructor is not null)
                {
                    skipReasons[destructor.Id] =
                        HasUnavailableAnnotation(destructor) ? UnavailableMemberReason
                        : IsUnexported(
                            declaration.QualifiedName,
                            "~" + declaration.QualifiedName[(declaration.QualifiedName.LastIndexOf("::", StringComparison.Ordinal) + 2)..],
                            declaration.Surface
                        )
                            ? UnexportedMemberReason
                        : "the class has no accessible destructor";
                }
            }

            foreach (
                var field in declarationMembers.Where(member =>
                    (member.Kind == "field" || member.Kind == "static_field")
                    && member.Access == "public"
                )
            )
            {
                if (
                    field.Kind == "static_field"
                    && ConstantFields.TryCSharpConstant(field, out _, out _)
                )
                {
                    // The projection is the constant itself; no shim entry is needed.
                    continue;
                }

                if (symbolDispatch)
                {
                    if (
                        !TryPlanSymbolField(
                            declaration,
                            field,
                            field.BitOffset ?? -1,
                            field.Id,
                            declarationNames,
                            publicDeclarationsByQualifiedName,
                            enumUnderlyingByName,
                            out var symbolGetter,
                            out var symbolSetter,
                            out var symbolFieldReason
                        )
                    )
                    {
                        skipReasons[field.Id] =
                            symbolFieldReason ?? "the field is not supported by symbol dispatch";
                        continue;
                    }

                    functions.Add(symbolGetter);
                    if (symbolSetter is not null)
                    {
                        functions.Add(symbolSetter);
                    }

                    continue;
                }

                if (field.VariableTemplate)
                {
                    skipReasons[field.Id] = "static variable templates are not projected";
                    continue;
                }

                if (
                    field.Kind == "static_field"
                    && !linkCarrier
                    && !(virtualDispatch && field.Inline)
                )
                {
                    skipReasons[field.Id] = "the static field requires linking against the carrier";
                    continue;
                }

                if (field.Type is null)
                {
                    skipReasons[field.Id] = "the field type is unavailable";
                    continue;
                }

                if (
                    !TryBuildField(
                        declaration,
                        field,
                        publicDeclarationsByQualifiedName,
                        declarationNames,
                        destroyableDeclarationIds,
                        enumUnderlyingByName,
                        allowOwnedByValue,
                        linkCarrier,
                        variants,
                        out var getter,
                        out var setter,
                        out var fieldReason
                    )
                )
                {
                    skipReasons[field.Id] = fieldReason ?? "the field type is not supported";
                    continue;
                }

                functions.Add(getter);
                if (setter is not null)
                {
                    functions.Add(setter);
                }
            }

            if (symbolDispatch || linkCarrier)
            {
                var inheritedFields = new Dictionary<string, (MemberRecord Field, long BitOffset)>(
                    StringComparer.Ordinal
                );
                CollectInheritedSymbolFields(
                    declaration.Id,
                    0,
                    new HashSet<string>(StringComparer.Ordinal) { declaration.Id },
                    0,
                    basesByDeclarationForFields,
                    membersByDeclaration,
                    inheritedFields
                );

                foreach (
                    var (baseField, bitOffset) in inheritedFields.Values.OrderBy(pair =>
                        pair.BitOffset
                    )
                )
                {
                    // A link-carrier class keeps its own member names on the managed wrapper; an
                    // inherited field shadowed by an own member would emit a duplicate property
                    // (Player::mUIAnimationComponent shadows the base field).
                    if (
                        !symbolDispatch
                        && declarationMembers.Any(member =>
                            member.Access == "public"
                            && string.Equals(member.Name, baseField.Name, StringComparison.Ordinal)
                        )
                    )
                    {
                        continue;
                    }

                    var syntheticId = baseField.Id + "::inherited::" + declaration.Id;
                    if (
                        !TryPlanSymbolField(
                            declaration,
                            baseField,
                            bitOffset,
                            syntheticId,
                            declarationNames,
                            publicDeclarationsByQualifiedName,
                            enumUnderlyingByName,
                            out var inheritedGetter,
                            out var inheritedSetter,
                            out _
                        )
                    )
                    {
                        continue;
                    }

                    if (!syntheticMembers.TryGetValue(declaration.Id, out var members))
                    {
                        members = [];
                        syntheticMembers[declaration.Id] = members;
                    }

                    members.Add(
                        new MemberRecord
                        {
                            Id = syntheticId,
                            DeclarationId = declaration.Id,
                            Kind = "field",
                            Name = baseField.Name,
                            Access = "public",
                            Static = false,
                            Type = baseField.Type,
                            BitOffset = bitOffset,
                            BitWidth = 0,
                        }
                    );
                    functions.Add(inheritedGetter);
                    if (inheritedSetter is not null)
                    {
                        functions.Add(inheritedSetter);
                    }
                }
            }

            foreach (
                var method in declarationMembers.Where(member =>
                    member.Kind is "method" or "operator" && member.Access == "public"
                )
            )
            {
                    Console.Error.WriteLine($"[d9] iter {declarationMembers.Count} names={string.Join(",", declarationMembers.Select(m => m.Name))}");
                string? reason = null;
                string? callAs = null;
                if (declaration.QualifiedName == "ll::command::ParamStorageType")
                {
                    foreach (var (memberName, index, _) in ParamStorageIndices)
                    {
                        if (memberName == method.Name)
                        {
                            callAs = $"get<{index}>";
                        }
                    }
                }
                if (HasUnavailableAnnotation(method))
                {
                    reason = UnavailableMemberReason;
                }
                else if (IsUnexported(declaration.QualifiedName, method.Name, declaration.Surface))
                {
                    // The header annotates it as exported but the library does not carry it, so
                    // the shim would compile and fail to link. Checked before the dispatch test
                    // because a member can have a vtable slot and still no exported symbol.
                    reason = UnexportedMemberReason;
                }
                else if (IsVirtualMirror(declaration.QualifiedName, method.Name, declaration.Surface))
                {
                    // A `$` non-virtual mirror of a virtual function. The mirror itself is not
                    // exported, but the virtual it mirrors is reachable through the vtable, so
                    // the shim calls that spelling and dispatch does the rest.
                    reason = null;
                    callAs = method.Name.TrimStart('$');
                }
                else if (symbolDispatch)
                {
                    if (method.Inline && (method.Defined || IsPatternCallable(method)))
                    {
                        // The body is in the header the shim includes; a template instance
                        // never gets a game symbol, so calling it directly is the only route.
                        // An implicit specialization has no body of its own; the body on the
                        // instantiation pattern is what the shim compiles.
                    }
                    else if (!HasDispatchEntry(method))
                    {
                        reason = "the member has no symbol or vtable slot in the IR";
                    }
                    else if (method.Pure && !method.Virtual)
                    {
                        // A pure declaration has no implementation symbol, but a vtable slot
                        // dispatches through the object's override.
                        reason = "the member is pure virtual";
                    }
                }
                else if (!linkSafe)
                {
                    reason = "the class is not link-safe in the current mode";
                }
                else if (
                    !(
                        callAs is not null
                        || (
                            virtualDispatch ? method.Inline || method.Virtual
                            : linkCarrier ? HasExportedSymbol(declaration, method)
                            // A pure declaration has no symbol to export; the object's
                            // override is reached through its vtable slot.
                            : method.Inline
                        )
                        || (method.Pure && method.Virtual)
                    )
                )
                {
                    reason = virtualDispatch
                        ? "the member requires linking against the carrier"
                        : "the member is not exported by the carrier";
                }
                else if (!virtualDispatch && method.Pure && !method.Virtual)
                {
                    reason = "the member is pure virtual";
                }
                else if (linkCarrier && IsUninstantiatedTemplateMember(method))
                {
                    // The body addresses CommandRegistry::parse<T>, a static member of a
                    // class template that the carrier never instantiates and never exports,
                    // so compiling the inline body leaves an unresolved import.
                    reason =
                        "the inline body addresses a template member the carrier does not export";
                }
                else if (
                    linkCarrier
                    && IsOverriddenBaseMember(
                        declaration,
                        method,
                        allDeclarationsByQualifiedName,
                        membersByDeclaration
                    )
                )
                {
                    // The derived specialization replaces this base member because the
                    // base body does not compile for that argument type.
                    reason =
                        "the derived specialization overrides this member and the base body is not instantiable";
                }
                else if (linkCarrier && IsUnavailableParserMember(method))
                {
                    // The inline body takes the address of CommandRegistry::parse<T>; the
                    // carrier instantiates that only for the parameter types its own
                    // commands register, so these have no import to link against.
                    reason =
                        "the carrier does not export the parser instantiation addressed by the inline body";
                }
                else if (linkCarrier && IsUncompilableInlineBody(method))
                {
                    reason = "the inline body does not compile for the projected argument types";
                }
                else if (method.MemberTemplate)
                {
                    reason = "member function templates are not projected";
                }
                else if (
                    string.Equals(method.Name, "operator=", StringComparison.Ordinal)
                    && declaration.Template is not null
                    && !method.Defined
                    && (!method.PatternDefined || IsMoveAssignment(method))
                )
                {
                    // Like the constructors: the pattern body of a copy assignment only
                    // assigns the payload, which is enough to compile; the move assignment
                    // forwards with std::move and needs the payload's move assignment.
                    reason = method.PatternDefined
                        ? "template move assignment operators are not projected"
                        : "the template assignment operator has no visible definition";
                }

                if (reason is not null)
                {
                    // A `$` mirror and the virtual it mirrors are two records of one C++
                    // member. The mirror resolves through the vtable and the plain one only
                    // through the missing symbol, so without this the developer-visible name
                    // is a stub while `_name` next to it works. Borrow the mirror's route.
                    var mirror = declarationMembers.FirstOrDefault(member =>
                        member.Name == "$" + method.Name
                        && IsVirtualMirror(declaration.QualifiedName, member.Name, declaration.Surface)
                    );
                        Console.Error.WriteLine($"[d7] mirror={mirror is not null} reason={reason} n={(method.Signature?.Parameters.Count, mirror?.Signature?.Parameters.Count)}");
                    if (
                        mirror is not null
                        && reason == "the member is not exported by the carrier"
                        && method.Signature?.Parameters.Count
                            == mirror.Signature?.Parameters.Count
                        && method.Signature is { } signature
                        && mirror.Signature is { } mirrorSignature
                        && signature
                            .Parameters.Select(parameter => parameter.Type)
                            .SequenceEqual(
                                mirrorSignature.Parameters.Select(parameter => parameter.Type),
                                StringComparer.Ordinal
                            )
                    )
                    {
                        callAs = method.Name;
                        reason = null;
                    }
                }

                if (reason is not null)
                {
                    skipReasons[method.Id] = reason;
                    continue;
                }

                if (
                    !TryBuildMethod(
                        declaration,
                        method,
                        publicDeclarationsByQualifiedName,
                        declarationNames,
                        destroyableDeclarationIds,
                        enumUnderlyingByName,
                        allowOwnedByValue,
                        symbolDispatch,
                        symbolDestroyableDeclarationIds,
                        symbolByValueReturns,
                        symbolByValueCopyRequired,
                        symbolVectorElements,
                        symbolOptionalRecords,
                        variants,
                        callables,
                        membersByDeclaration,
                        out var function,
                        out reason
                    )
                )
                {
                    skipReasons[method.Id] = reason ?? "the member cannot be projected";
                    continue;
                }

                if (
                    symbolDispatch
                    && !IsSymbolDispatchSupported(
                        function,
                        symbolByValueReturns,
                        symbolVectorElements,
                        symbolOptionalRecords,
                        out reason
                    )
                )
                {
                    skipReasons[method.Id] =
                        reason ?? "the member is not supported by symbol dispatch";
                    continue;
                }

                if (callAs is not null)
                {
                    function.CallAsMemberName = callAs;
                }

                // `CommandOutput::success` and `addMessage` resolve against the runtime import
                // library at link time but have no matching export in the shipped runtime, so
                // the call delay-loads and dies. The header body only touches public fields and
                // an inline constructor, so write it out instead of calling the symbol.
                //
                // The inline constructor alone is not enough: when `mMessages` is full the append
                // relocates the existing elements through the out-of-line MCAPI copy constructor,
                // which fails to resolve the same way (a second target on one `execute as`
                // crashed the process). Grow field-wise into fresh storage first, so the append
                // below only ever runs into spare capacity.
                if (
                    declaration.QualifiedName == "CommandOutput"
                    && method.Name is "success" or "error"
                )
                {
                    var kind = method.Name == "success" ? "Success" : "Error";
                    var bump = method.Name == "success" ? "hs_out->mSuccessCount++;" : "";
                    function.BodyOverride =
                        "([&]{ auto* hs_out = {self}; "
                        + "if (hs_out->mMessages.size() == hs_out->mMessages.capacity()) { "
                        + "std::vector<CommandOutputMessage> hs_rebuilt; "
                        + "hs_rebuilt.reserve(hs_out->mMessages.size() + 1); "
                        + "for (auto const& hs_m : hs_out->mMessages) { "
                        + "hs_rebuilt.emplace_back(); "
                        + "hs_rebuilt.back().mType = hs_m.mType; "
                        + "hs_rebuilt.back().mMessageId = hs_m.mMessageId; "
                        + "hs_rebuilt.back().mParams = hs_m.mParams; } "
                        + "hs_out->mMessages.swap(hs_rebuilt); } "
                        + $"hs_out->mMessages.emplace_back(CommandOutputMessageType::{kind}, std::string(msgId_data, msgId_size)); "
                        + bump
                        + " }())";
                }

                functions.Add(function);

                if (
                    TryBuildStringReferenceSetter(
                        declaration,
                        method,
                        function,
                        declarationNames,
                        declarationMembers,
                        out var setter
                    )
                )
                {
                    functions.Add(setter);
                }
            }
        }

        // Upcasts and RTTI downcasts are synthetic table functions. They alias the same object
        // and always produce borrowed wrappers; no ownership is transferred.
        var castableDeclarationIds = symbolDispatch
            ? new HashSet<string>(StringComparer.Ordinal)
            : declarations
                .Select(declaration => declaration.Id)
                .Where(id => !uncastableDeclarationIds.Contains(id))
                .ToHashSet(StringComparer.Ordinal);
        var castNamesByDeclaration = declarations.ToDictionary(
            declaration => declaration.Id,
            declaration => new HashSet<string>(
                membersByDeclaration.TryGetValue(declaration.Id, out var declarationMembers)
                    ? declarationMembers
                        .Where(member => member.Access == "public")
                        .Select(member => TypeNames.Sanitize(member.Name))
                    : [],
                StringComparer.Ordinal
            ),
            StringComparer.Ordinal
        );

        string CastMemberName(string ownerId, string candidate, string targetId)
        {
            var names = castNamesByDeclaration[ownerId];
            if (names.Add(candidate))
            {
                return candidate;
            }

            var suffixed = candidate + "_" + CSharpNaming.ShortHash(targetId);
            names.Add(suffixed);
            return suffixed;
        }

        var castPairs = new List<(DeclarationRecord Derived, DeclarationRecord Base)>();
        var emittedCastPairs = new HashSet<(string Derived, string Base)>();

        // A base reached over two different subobject paths makes the static_cast ambiguous;
        // the shim has no way to pick one.
        int CountBasePaths(string id, string target, int depth)
        {
            if (depth > 32 || !publicBaseInfosByDeclaration.TryGetValue(id, out var bases))
            {
                return 0;
            }

            var count = 0;
            foreach (var baseInfo in bases)
            {
                count += string.Equals(baseInfo.DeclarationId, target, StringComparison.Ordinal)
                    ? 1
                    : CountBasePaths(baseInfo.DeclarationId, target, depth + 1);
                if (count > 1)
                {
                    return 2;
                }
            }

            return count;
        }

        foreach (var declaration in declarations)
        {
            if (
                !castableDeclarationIds.Contains(declaration.Id)
                || !publicBaseInfosByDeclaration.TryGetValue(declaration.Id, out var baseInfos)
            )
            {
                continue;
            }

            var pending = new Stack<string>(baseInfos.Select(baseInfo => baseInfo.DeclarationId));
            var visited = new HashSet<string>(StringComparer.Ordinal) { declaration.Id };
            while (pending.Count > 0)
            {
                var baseId = pending.Pop();
                if (
                    !visited.Add(baseId)
                    || !castableDeclarationIds.Contains(baseId)
                    || !allDeclarationsById.TryGetValue(baseId, out var baseDeclaration)
                    || baseDeclaration.Kind is not ("class" or "struct" or "union")
                    || baseDeclaration.Access != "public"
                    || !string.Equals(
                        baseDeclaration.Surface,
                        declaration.Surface,
                        StringComparison.Ordinal
                    )
                    || !declarationNames.ContainsKey(baseId)
                )
                {
                    continue;
                }

                if (baseDeclaration.QualifiedName.StartsWith("std::", StringComparison.Ordinal))
                {
                    continue;
                }

                if (
                    emittedCastPairs.Add((declaration.Id, baseId))
                    && CountBasePaths(declaration.Id, baseId, 0) < 2
                )
                {
                    castPairs.Add((declaration, baseDeclaration));
                }

                if (publicBaseInfosByDeclaration.TryGetValue(baseId, out var nextBases))
                {
                    foreach (var next in nextBases)
                    {
                        pending.Push(next.DeclarationId);
                    }
                }
            }
        }

        foreach (var (declaration, baseDeclaration) in castPairs)
        {
            if (
                !declarationNames.TryGetValue(declaration.Id, out var derivedName)
                || !declarationNames.TryGetValue(baseDeclaration.Id, out var baseName)
            )
            {
                continue;
            }

            var upcastId = declaration.Id + "::cast::up::" + baseDeclaration.Id;
            functions.Add(
                new AbiFunction
                {
                    CppName = "hs_cast_" + CSharpNaming.ShortHash(upcastId),
                    Kind = AbiFunctionKind.Cast,
                    CastKind = AbiCastKind.Upcast,
                    Surface = declaration.Surface,
                    DeclarationId = declaration.Id,
                    MemberId = upcastId,
                    ClassCppName = declaration.QualifiedName,
                    ClassName = derivedName,
                    TargetCppName = baseDeclaration.QualifiedName,
                    TargetDeclarationId = baseDeclaration.Id,
                    NativeMemberName = "",
                    CSharpMemberName = CastMemberName(
                        declaration.Id,
                        "As" + baseName.ClassName,
                        baseDeclaration.Id
                    ),
                    ReturnKind = AbiKind.Opaque,
                    NativeReturnType = baseDeclaration.QualifiedName + " *",
                    ReturnWrapperType =
                        "global::" + baseName.NamespaceName + "." + baseName.ClassName,
                }
            );

            if (!polymorphicDeclarationIds.Contains(baseDeclaration.Id))
            {
                continue;
            }

            var downcastId = baseDeclaration.Id + "::cast::down::" + declaration.Id;
            functions.Add(
                new AbiFunction
                {
                    CppName = "hs_cast_" + CSharpNaming.ShortHash(downcastId),
                    Kind = AbiFunctionKind.Cast,
                    CastKind = AbiCastKind.Downcast,
                    Surface = baseDeclaration.Surface,
                    DeclarationId = baseDeclaration.Id,
                    MemberId = downcastId,
                    ClassCppName = baseDeclaration.QualifiedName,
                    ClassName = baseName,
                    TargetCppName = declaration.QualifiedName,
                    TargetDeclarationId = declaration.Id,
                    NativeMemberName = "",
                    CSharpMemberName = CastMemberName(
                        baseDeclaration.Id,
                        "TryAs" + derivedName.ClassName,
                        declaration.Id
                    ),
                    ReturnKind = AbiKind.Opaque,
                    NativeReturnType = declaration.QualifiedName + " *",
                    ReturnWrapperType =
                        "global::" + derivedName.NamespaceName + "." + derivedName.ClassName,
                    ReturnNullable = true,
                }
            );
        }

        // Every final event type gets its id from getEventId<T>; the canonical-name
        // spelling depends on the compiler's function signature macro, so it is safer to
        // let the carrier's own constant produce it.
        var eventDeclarationIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declaration in declarations)
        {
            if (
                declaration.Surface != "levilamina"
                || declaration.Template is not null
                || !declarationNames.ContainsKey(declaration.Id)
            )
            {
                continue;
            }

            // A final type goes through getEventId<T>, which is what the carrier itself
            // uses. getEventId<T> static-asserts finality, so an abstract base (an interceptor
            // takes its id through the base) falls back to the same type-name constant the
            // macro would produce, without instantiating the template.
            var isFinal = declaration.Attributes.Any(attribute =>
                string.Equals(attribute.Name, "final", StringComparison.Ordinal)
            );

            var isEvent = false;
            var pending = new Queue<string>([declaration.Id]);
            var seen = new HashSet<string>(StringComparer.Ordinal) { declaration.Id };
            while (pending.Count > 0)
            {
                var current = pending.Dequeue();
                if (string.Equals(current, "levilamina:ll::event::Event", StringComparison.Ordinal))
                {
                    isEvent = true;
                    break;
                }

                if (!publicBaseInfosByDeclaration.TryGetValue(current, out var bases))
                {
                    continue;
                }

                foreach (var baseInfo in bases)
                {
                    if (seen.Add(baseInfo.DeclarationId))
                    {
                        pending.Enqueue(baseInfo.DeclarationId);
                    }
                }
            }

            if (!isEvent)
            {
                continue;
            }

            var eventName = declarationNames[declaration.Id];
            var eventIdId = declaration.Id + "::event-id";
            functions.Add(
                new AbiFunction
                {
                    CppName = "hs_event_id_" + CSharpNaming.ShortHash(eventIdId),
                    Kind = AbiFunctionKind.EventId,
                    Surface = declaration.Surface,
                    DeclarationId = declaration.Id,
                    MemberId = eventIdId,
                    ClassCppName = declaration.QualifiedName,
                    ClassName = eventName,
                    NativeMemberName = "event-id",
                    CSharpMemberName = "eventId",
                    ReturnKind = AbiKind.Opaque,
                    NativeReturnType = "ll::event::EventIdView",
                    Parameters = [],
                    Static = true,
                    // getEventId<T> only compiles for a final type.
                    EventIdUsesTypeName = !isFinal,
                }
            );
            eventDeclarationIds.Add(declaration.Id);
        }

        // A director is generated for an abstract class with exactly one pure virtual method
        // returning void, taking one reference/pointer, and a public virtual destructor.
        // returning void, taking one reference/pointer, and a public virtual destructor.
        // The constructor must use only scalar, enum, or shared parameters so the factory
        // can forward them without extra prelude.
        static bool IsDirectorConstructorParameter(AbiParameter parameter) =>
            !parameter.IsOptional
            && !parameter.IsUniquePtrParam
            && !parameter.IsVector
            && !parameter.IsMap
            && (
                parameter.Kind == AbiKind.Shared
                || parameter.Kind
                    is AbiKind.Bool
                        or AbiKind.I8
                        or AbiKind.U8
                        or AbiKind.I16
                        or AbiKind.U16
                        or AbiKind.I32
                        or AbiKind.U32
                        or AbiKind.I64
                        or AbiKind.U64
                        or AbiKind.USize
                        or AbiKind.ISize
                        or AbiKind.F32
                        or AbiKind.F64
            );

        static bool IsDirectorCallbackParameter(AbiParameter parameter)
        {
            if (
                parameter.IsOptional
                || parameter.IsUniquePtrParam
                || parameter.IsVector
                || parameter.IsMap
            )
            {
                return false;
            }

            if (parameter.Kind == AbiKind.Opaque)
            {
                var core = StripTopLevelQualifiers(parameter.NativeType);
                var isPointer = core.EndsWith("*", StringComparison.Ordinal);
                var isReference =
                    core.EndsWith("&", StringComparison.Ordinal)
                    && !core.EndsWith("&&", StringComparison.Ordinal);
                if (!isPointer && !isReference)
                {
                    return false;
                }

                var pointee = StripTopLevelQualifiers(core[..^1].TrimEnd());
                return !pointee.EndsWith("*", StringComparison.Ordinal)
                    && !pointee.EndsWith("&", StringComparison.Ordinal);
            }

            return parameter.Kind
                is AbiKind.Bool
                    or AbiKind.I8
                    or AbiKind.U8
                    or AbiKind.I16
                    or AbiKind.U16
                    or AbiKind.I32
                    or AbiKind.U32
                    or AbiKind.I64
                    or AbiKind.U64
                    or AbiKind.USize
                    or AbiKind.ISize
                    or AbiKind.F32
                    or AbiKind.F64;
        }

        foreach (var declaration in declarations)
        {
            if (
                !castableDeclarationIds.Contains(declaration.Id)
                || declaration.Template is not null
                || !membersByDeclaration.TryGetValue(declaration.Id, out var directorMembers)
            )
            {
                continue;
            }

            var pureMethods = directorMembers
                .Where(member =>
                    member.Pure
                    && member.Kind == "method"
                    && member.Access is "public" or "protected"
                )
                .ToList();
            if (pureMethods.Count != 1)
            {
                continue;
            }

            var callMethod = pureMethods[0];
            var callSignature = callMethod.Signature;
            if (callSignature is null || callSignature.Variadic)
            {
                continue;
            }

            var callbackParameters = new List<AbiParameter>();
            var callbackUsable = true;
            foreach (var parameter in callSignature.Parameters)
            {
                if (
                    !TryMapParameter(
                        declaration.Surface,
                        parameter.Name,
                        parameter.Type,
                        publicDeclarationsByQualifiedName,
                        declarationNames,
                        destroyableDeclarationIds,
                        enumUnderlyingByName,
                        linkCarrier,
                        symbolDispatch,
                        variants,
                        out var mapped,
                        out _
                    ) || !IsDirectorCallbackParameter(mapped)
                )
                {
                    callbackUsable = false;
                    break;
                }

                callbackParameters.Add(mapped);
            }

            ApplySignatureQualifiers(callbackParameters, callSignature.Parameters);

            if (!callbackUsable)
            {
                continue;
            }

            var returnText = callSignature.ReturnType.Trim();
            AbiKind directorReturnKind;
            if (string.Equals(returnText, "void", StringComparison.Ordinal))
            {
                directorReturnKind = AbiKind.Void;
            }
            else if (
                !(
                    TryMapEnumUnderlying(returnText, enumUnderlyingByName, out directorReturnKind)
                    || TryMapFundamental(returnText, out directorReturnKind)
                )
            )
            {
                continue;
            }

            var destructor = directorMembers.FirstOrDefault(member => member.Kind == "destructor");
            if (
                destructor is null
                || !destructor.Virtual
                || destructor.Access != "public"
                || !(
                    virtualDispatch ? destructor.Inline
                    : linkCarrier ? HasExportedSymbol(declaration, destructor)
                    : destructor.Inline
                )
            )
            {
                continue;
            }

            var directorParameters = new List<AbiParameter>();
            var hasConstructor = !directorMembers.Any(member => member.Kind == "constructor");
            foreach (
                var constructor in directorMembers
                    .Where(member =>
                        member.Kind == "constructor" && member.Access is "public" or "protected"
                    )
                    .OrderBy(member => member.Id, StringComparer.Ordinal)
            )
            {
                if (constructor.Signature is null || constructor.Signature.Variadic)
                {
                    continue;
                }

                if (
                    !(
                        virtualDispatch ? constructor.Inline
                        : linkCarrier ? HasExportedSymbol(declaration, constructor)
                        : constructor.Inline
                    )
                )
                {
                    continue;
                }

                var parameters = new List<AbiParameter>();
                var usable = true;
                foreach (var parameter in constructor.Signature.Parameters)
                {
                    if (
                        !TryMapParameter(
                            declaration.Surface,
                            parameter.Name,
                            parameter.Type,
                            publicDeclarationsByQualifiedName,
                            declarationNames,
                            destroyableDeclarationIds,
                            enumUnderlyingByName,
                            linkCarrier,
                            symbolDispatch,
                            variants,
                            out var mapped,
                            out _
                        ) || !IsDirectorConstructorParameter(mapped)
                    )
                    {
                        usable = false;
                        break;
                    }

                    parameters.Add(mapped);
                }

                if (!usable)
                {
                    continue;
                }

                directorParameters = parameters;
                hasConstructor = true;
                break;
            }

            if (!hasConstructor)
            {
                continue;
            }

            var constructorCount = directorParameters.Count;
            directorParameters.Add(
                new AbiParameter
                {
                    Name = "invoke",
                    Kind = AbiKind.Opaque,
                    NativeType = "void*",
                }
            );
            directorParameters.Add(
                new AbiParameter
                {
                    Name = "userData",
                    Kind = AbiKind.Opaque,
                    NativeType = "void*",
                }
            );
            directorParameters.Add(
                new AbiParameter
                {
                    Name = "release",
                    Kind = AbiKind.Opaque,
                    NativeType = "void*",
                }
            );

            var directorId = declaration.Id + "::director";
            functions.Add(
                new AbiFunction
                {
                    CppName = "hs_director_" + CSharpNaming.ShortHash(directorId),
                    Kind = AbiFunctionKind.DirectorCreate,
                    Surface = declaration.Surface,
                    DeclarationId = declaration.Id,
                    MemberId = directorId,
                    ClassCppName = declaration.QualifiedName,
                    ClassName = declarationNames[declaration.Id],
                    NativeMemberName = callMethod.Name,
                    CSharpMemberName = CastMemberName(
                        declaration.Id,
                        "CreateDirector",
                        callMethod.Id
                    ),
                    ReturnKind = AbiKind.Shared,
                    NativeReturnType = "std::shared_ptr<" + declaration.QualifiedName + ">",
                    SharedWrapper = SharedWrapperKind.SharedPtr,
                    ReturnNullable = true,
                    Parameters = directorParameters,
                    Static = true,
                    DirectorConstructorParameterCount = constructorCount,
                    DirectorCallbackParameters = callbackParameters,
                    DirectorReturnKind = directorReturnKind,
                    DirectorReturnNativeType = returnText,
                    DirectorMethodIsConst = callSignature.Const,
                }
            );
        }

        // Namespace-level functions are emitted as static C# classes. An inline body compiles
        // into the shim; a carrier export can also be called through the import library, so
        // out-of-line functions are eligible when link-carrier is on.
        static bool IsFreeFunctionParameterSupported(AbiParameter parameter)
        {
            if (parameter.Kind == AbiKind.StringView)
            {
                return !IsNonConstLValueReference(parameter.NativeType);
            }

            if (parameter.Kind != AbiKind.Opaque)
            {
                // Vectors, optionals, unique pointers, maps, shared handles, callbacks and
                // scalars project through the same argument builder the member path uses.
                return true;
            }

            var core = StripTopLevelQualifiers(parameter.NativeType);
            var isPointer = core.EndsWith("*", StringComparison.Ordinal);
            var isReference =
                core.EndsWith("&", StringComparison.Ordinal)
                && !core.EndsWith("&&", StringComparison.Ordinal);
            if (!isPointer && !isReference)
            {
                // A by-value record crosses through its copy constructor.
                return IsValidCppQualifiedName(core);
            }

            var pointee = StripTopLevelQualifiers(core[..^1].TrimEnd());
            if (pointee.EndsWith("*", StringComparison.Ordinal))
            {
                // A pointer-to-pointer parameter (hook's `FuncPtr* originalFunc`) is the
                // address of the caller's pointer, so it crosses the ABI as a raw nint.
                return IsValidCppQualifiedName(pointee[..^1].TrimEnd());
            }

            return !pointee.EndsWith("&", StringComparison.Ordinal)
                && IsValidCppQualifiedName(pointee);
        }

        var functionStubs = new List<AbiFunctionStub>();
        if (linkCarrier || virtualDispatch)
        {
            var occupiedFunctionTypeNames = declarationNames
                .Values.Select(name => name.NamespaceName + "." + name.ClassName)
                .ToHashSet(StringComparer.Ordinal);
            var functionClassNamesByNamespace = new Dictionary<string, DeclarationName>(
                StringComparer.Ordinal
            );
            var freeFunctionCandidates =
                new List<(
                    DeclarationRecord Function,
                    DeclarationName ClassName,
                    string BaseName,
                    string? StubReason
                )>();

            foreach (
                var function in records
                    .OfType<DeclarationRecord>()
                    .Where(declaration => declaration.Kind == "function")
                    .OrderBy(declaration => declaration.Id, StringComparer.Ordinal)
            )
            {
                // In virtual-dispatch mode the shim compiles the umbrella that declares the
                // function; a body recorded as not visible is still in that translation unit
                // when the declaration is inline.
                var callableInline = function.Inline && (function.Defined || virtualDispatch);
                var callableImported =
                    linkCarrier
                    && (HasExportAttribute(function.Attributes) || HasExportMacro(function.Macros));
                // A mapped comparison operator has an identifier name in C#, so validate the
                // projected name rather than the native spelling.
                var nameParts = TypeNames.SplitQualifiedName(function.QualifiedName).ToList();
                var mappedOperatorName =
                    nameParts.Count > 0
                    && nameParts[^1].StartsWith("operator", StringComparison.Ordinal)
                        ? OperatorMethodName(nameParts[^1])
                        : null;
                var validName =
                    nameParts.Count > 0
                    && IsValidCppQualifiedName(
                        string.Join(
                            "::",
                            nameParts
                                .Take(nameParts.Count - 1)
                                .Append(mappedOperatorName ?? nameParts[^1])
                        )
                    );
                var signature = function.Signature;
                if (
                    function.Access != "public"
                    || function.Template is not null
                    || signature is null
                    || function.Source is null
                    || !IsNativeSourceAvailable(nativeRoot, function.Source.File)
                )
                {
                    continue;
                }

                var parts = TypeNames.SplitQualifiedName(function.QualifiedName).ToList();
                if (parts.Count == 0)
                {
                    continue;
                }

                var nativeName = parts[^1];
                if (RequiresExplicitTemplateArguments(nativeRoot, function.Source, nativeName))
                {
                    // The record is a function-template specialization the header spells with
                    // explicit arguments, and nothing in the call deduces them; the shim would
                    // have to repeat template arguments the IR does not carry.
                    continue;
                }

                var baseName = nativeName.StartsWith("operator", StringComparison.Ordinal)
                    ? OperatorMethodName(nativeName) ?? TypeNames.Sanitize(nativeName)
                    : TypeNames.Sanitize(nativeName);
                if (string.IsNullOrEmpty(baseName))
                {
                    continue;
                }

                // A public function that cannot be projected still keeps a reasoned stub, so
                // the declaration never disappears from the surface without a trace.
                string? stubReason = null;
                if (signature.Variadic)
                {
                    stubReason = "variadic functions are not supported";
                }
                else if (function.Consteval)
                {
                    stubReason = "consteval functions cannot be called at runtime";
                }
                else if (!callableInline && !callableImported)
                {
                    stubReason = "the function is not exported by the carrier";
                }
                else if (!validName || HasMsvcInternalTypeName(function.QualifiedName))
                {
                    stubReason = "the native name is not a valid C++ qualified name";
                }
                else if (
                    HasMsvcInternalTypeName(signature.ReturnType)
                    || signature.Parameters.Any(parameter =>
                        HasMsvcInternalTypeName(parameter.Type)
                    )
                )
                {
                    stubReason =
                        "the signature uses an implementation-specific standard library type";
                }
                else if (
                    HasUnnameableTypeName(signature.ReturnType)
                    || signature.Parameters.Any(parameter => HasUnnameableTypeName(parameter.Type))
                )
                {
                    stubReason = "the signature uses a type the binding cannot name";
                }

                var surfaceNamespace =
                    "Hosihikari.Binding."
                    + TypeNames.SurfaceNamespace(function.Surface)
                    + ".Interop";
                var namespaceName =
                    parts.Count > 1
                        ? surfaceNamespace
                            + "."
                            + string.Join(
                                ".",
                                parts.Take(parts.Count - 1).Select(TypeNames.Sanitize)
                            )
                        : surfaceNamespace;

                if (!functionClassNamesByNamespace.TryGetValue(namespaceName, out var className))
                {
                    var candidate = "Functions";
                    if (!occupiedFunctionTypeNames.Add(namespaceName + "." + candidate))
                    {
                        candidate = "NativeFunctions";
                        if (!occupiedFunctionTypeNames.Add(namespaceName + "." + candidate))
                        {
                            candidate = "NativeFunctions_" + CSharpNaming.ShortHash(namespaceName);
                            occupiedFunctionTypeNames.Add(namespaceName + "." + candidate);
                        }
                    }

                    className = new DeclarationName(namespaceName, namespaceName, candidate);
                    functionClassNamesByNamespace[namespaceName] = className;
                }

                freeFunctionCandidates.Add((function, className, baseName, stubReason));
            }

            foreach (
                var group in freeFunctionCandidates.GroupBy(candidate =>
                    (
                        candidate.ClassName.NamespaceName,
                        candidate.ClassName.ClassName,
                        candidate.BaseName
                    )
                )
            )
            {
                var duplicate = group.Count() > 1;
                foreach (var candidate in group)
                {
                    var csharpMemberName = duplicate
                        ? candidate.BaseName + "_" + CSharpNaming.ShortHash(candidate.Function.Id)
                        : candidate.BaseName;
                    void AddFunctionStub(string reason) =>
                        functionStubs.Add(
                            new AbiFunctionStub
                            {
                                Surface = candidate.Function.Surface,
                                NamespaceName = candidate.ClassName.NamespaceName,
                                ClassName = candidate.ClassName.ClassName,
                                CSharpMemberName = csharpMemberName,
                                ReturnType = candidate.Function.Signature!.ReturnType,
                                Parameters = candidate.Function.Signature.Parameters,
                                Reason = reason,
                            }
                        );

                    if (candidate.StubReason is not null)
                    {
                        AddFunctionStub(candidate.StubReason);
                        continue;
                    }

                    if (
                        !TryMapReturnType(
                            candidate.Function.Surface,
                            candidate.Function.Signature!.ReturnType,
                            publicDeclarationsByQualifiedName,
                            declarationNames,
                            destroyableDeclarationIds,
                            enumUnderlyingByName,
                            linkCarrier,
                            symbolDispatch,
                            symbolDestroyableDeclarationIds,
                            null,
                            variants,
                            callables,
                            out var returnKind,
                            out var nativeReturnType,
                            out var returnWrapperType,
                            out var returnOwned,
                            out var returnUniquePtr,
                            out var returnOptional,
                            out var returnArray,
                            out var returnSpan,
                            out var arrayElementKind,
                            out var arrayElementType,
                            out var arrayElementSharedWrapper,
                            out var arrayElementOwnership,
                            out var arrayElementWrapperType,
                            out var arrayElementNativeType,
                            out var sharedWrapper,
                            out var timeConversion,
                            out var timeClockType,
                            out var timeDurationType,
                            out var specialValue,
                            out var specialValueType,
                            out var mapKeyKind,
                            out var mapValueKind,
                            out var mapValueWrapperType,
                            out var mapValueOwnership,
                            out var mapValueNativeType,
                            out var returnNullable,
                            out var returnExpected,
                            out var expectedErrorType,
                            out var returnVariant,
                            out var returnCallable,
                            out var returnGameRef,
                            out var returnGameRefType,
                            out var returnReason
                        )
                    )
                    {
                        AddFunctionStub(returnReason ?? "the return type is not supported");
                        continue;
                    }

                    var parameters = new List<AbiParameter>();
                    var usable = true;
                    foreach (var parameter in candidate.Function.Signature.Parameters)
                    {
                        if (
                            !TryMapParameter(
                                candidate.Function.Surface,
                                parameter.Name,
                                parameter.Type,
                                publicDeclarationsByQualifiedName,
                                declarationNames,
                                destroyableDeclarationIds,
                                enumUnderlyingByName,
                                linkCarrier,
                                symbolDispatch,
                                variants,
                                out var mapped,
                                out var parameterReason
                            )
                        )
                        {
                            AddFunctionStub(
                                parameterReason ?? "the parameter type is not supported"
                            );
                            usable = false;
                            break;
                        }

                        if (!IsFreeFunctionParameterSupported(mapped))
                        {
                            AddFunctionStub(
                                "the parameter type is not supported by a free function"
                            );
                            usable = false;
                            break;
                        }

                        parameters.Add(mapped);
                    }

                    if (!usable)
                    {
                        continue;
                    }

                    ApplySignatureQualifiers(parameters, candidate.Function.Signature.Parameters);
                    AssignUniqueParameterNames(parameters);

                    var nativeLeaf = TypeNames.SplitQualifiedName(candidate.Function.QualifiedName);
                    var operatorLeaf =
                        nativeLeaf.Count > 0
                        && nativeLeaf[^1].StartsWith("operator", StringComparison.Ordinal)
                        && OperatorMethodName(nativeLeaf[^1]) is not null
                            ? nativeLeaf[^1]
                            : null;

                    functions.Add(
                        new AbiFunction
                        {
                            CppName =
                                "hs_function_" + CSharpNaming.ShortHash(candidate.Function.Id),
                            Kind = AbiFunctionKind.FreeFunction,
                            Surface = candidate.Function.Surface,
                            DeclarationId = candidate.Function.Id,
                            MemberId = candidate.Function.Id,
                            ClassCppName = candidate.Function.QualifiedName,
                            ClassName = candidate.ClassName,
                            // A comparison operator may be a hidden friend of a class template;
                            // the unqualified name lets ADL find it.
                            NativeMemberName = operatorLeaf ?? candidate.Function.QualifiedName,
                            CSharpMemberName = csharpMemberName,
                            ReturnKind = returnKind,
                            NativeReturnType = nativeReturnType,
                            ReturnPathBuffer = IsPathBufferType(
                                candidate.Function.Signature.ReturnType
                            ),
                            ReturnWrapperType = returnWrapperType,
                            ReturnOwned = returnOwned,
                            ReturnUniquePtr = returnUniquePtr,
                            ReturnOptional = returnOptional,
                            ReturnOptionalPointer =
                                returnOptional
                                && HasTopLevelPointer(candidate.Function.Signature!.ReturnType),
                            ReturnArray = returnArray,
                            ReturnSpan = returnSpan,
                            ArrayElementKind = arrayElementKind,
                            ArrayElementType = arrayElementType,
                            ArrayElementSharedWrapper = arrayElementSharedWrapper,
                            ArrayElementOwnership = arrayElementOwnership,
                            ArrayElementWrapperType = arrayElementWrapperType,
                            ArrayElementNativeType = arrayElementNativeType,
                            SharedWrapper = sharedWrapper,
                            TimeConversion = timeConversion,
                            TimeClockType = timeClockType,
                            TimeDurationType = timeDurationType,
                            SpecialValue = specialValue,
                            SpecialValueType = specialValueType,
                            MapKeyKind = mapKeyKind,
                            MapValueKind = mapValueKind,
                            MapValueWrapperType = mapValueWrapperType,
                            MapValueOwnership = mapValueOwnership,
                            MapValueNativeType = mapValueNativeType,
                            ReturnNullable = returnNullable,
                            ReturnExpected = returnExpected,
                            ExpectedErrorType = expectedErrorType,
                            VariantInfo = returnVariant,
                            CallableInfo = returnCallable,
                            Parameters = parameters,
                            Static = true,
                        }
                    );
                }
            }
        }

        if (symbolDispatch)
        {
            // A by-value vector return copies record elements into owned, aligned blocks. The
            // managed array constructs owning wrappers, so each element type needs a destroy
            // entry even when the class has no constructors or other owned path.
            var destroyableIds = functions
                .Where(function => function.Kind == AbiFunctionKind.Destroy)
                .Select(function => function.DeclarationId)
                .ToHashSet(StringComparer.Ordinal);
            var ownedElementNames = functions
                .Where(function =>
                    function.ReturnArray
                    && function.ArrayElementOwnership == ArrayElementOwnership.RecordCopy
                )
                .Select(function => function.ArrayElementNativeType)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .ToList();
            foreach (var elementName in ownedElementNames)
            {
                if (
                    !symbolVectorElements.TryGetValue(elementName, out var elementDeclaration)
                    || !declarationNames.ContainsKey(elementDeclaration.Id)
                    || !destroyableIds.Add(elementDeclaration.Id)
                )
                {
                    continue;
                }

                functions.Add(BuildDestroy(elementDeclaration, declarationNames, false));
            }
        }

        var usedVariants = functions
            .SelectMany(function =>
                function
                    .Parameters.Select(parameter => parameter.VariantInfo)
                    .Append(function.VariantInfo)
            )
            .OfType<VariantAbiInfo>()
            .Distinct()
            .ToList();
        foreach (var variant in usedVariants)
        {
            variant.Used = true;
            functions.AddRange(BuildVariantFunctions(variant));
        }

        var usedCallables = functions
            .Select(function => function.CallableInfo)
            .OfType<CallableAbiInfo>()
            .Distinct()
            .ToList();
        foreach (var callable in usedCallables)
        {
            functions.AddRange(BuildCallableFunctions(callable));
        }

        // Table field names use the first 32 bits of a SHA-256; with tens of thousands of
        // functions a collision is possible and would define one C symbol twice. Extend
        // the colliding name deterministically so both sides keep the same spelling.
        var usedFunctionNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var function in functions)
        {
            if (usedFunctionNames.Add(function.CppName))
            {
                continue;
            }

            var suffix = 1;
            string uniqueName;
            do
            {
                uniqueName =
                    function.CppName
                    + "_"
                    + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
                suffix++;
            } while (!usedFunctionNames.Add(uniqueName));

            function.CppName = uniqueName;
        }

        var ordered = functions
            .Where(function => !IsUnprojectable(function))
            .GroupBy(function => function.Surface, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .SelectMany(group =>
                group
                    .OrderBy(function => function.DeclarationId, StringComparer.Ordinal)
                    .ThenBy(function => function.MemberId, StringComparer.Ordinal)
                    .ThenBy(function => function.Kind)
                    .ThenBy(function => function.CppName, StringComparer.Ordinal)
            )
            .ToList();

        // The include set is taken from the unfiltered list. A carrier header often completes
        // a type only implicitly, by being included before the next header uses it; dropping
        // an entry must not drop its header, or unrelated members fail with an incomplete
        // type on the next compile - which is exactly what happened when an entry exclusion
        // first removed its own include.
        var includeSources = functions
            .GroupBy(function => function.Surface, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<AbiFunction>)group.ToList(),
                StringComparer.Ordinal
            );

        var indexBySurface = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var function in ordered)
        {
            indexBySurface.TryGetValue(function.Surface, out var index);
            function.Index = index;
            indexBySurface[function.Surface] = index + 1;
        }

        return new AbiPlan(
            ordered,
            includeSources,
            declarationNames,
            linkCarrier,
            llAllocator,
            virtualDispatch,
            symbolDispatch,
            skipReasons,
            syntheticMembers.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<MemberRecord>)pair.Value,
                StringComparer.Ordinal
            ),
            usedVariants,
            usedCallables,
            functionStubs
        );
    }

    public static string CppType(AbiKind kind) =>
        kind switch
        {
            AbiKind.Void => "void",
            AbiKind.Bool => "bool",
            AbiKind.I8 => "std::int8_t",
            AbiKind.U8 => "std::uint8_t",
            AbiKind.I16 => "std::int16_t",
            AbiKind.U16 => "std::uint16_t",
            AbiKind.I32 => "std::int32_t",
            AbiKind.U32 => "std::uint32_t",
            AbiKind.I64 => "std::int64_t",
            AbiKind.U64 => "std::uint64_t",
            AbiKind.USize => "std::size_t",
            AbiKind.ISize => "std::ptrdiff_t",
            AbiKind.F32 => "float",
            AbiKind.F64 => "double",
            AbiKind.Opaque => "void*",
            AbiKind.StringView => "HosihikariStringView",
            AbiKind.Callback => "void*",
            AbiKind.ArrayView => "HosihikariArrayView",
            AbiKind.Vector => "void",
            AbiKind.Shared => "HosihikariSharedHandle",
            AbiKind.MapView => "HosihikariArrayView",
            _ => "void",
        };

    public static string CSharpType(AbiKind kind) =>
        kind switch
        {
            AbiKind.Void => "void",
            AbiKind.Bool => "bool",
            AbiKind.I8 => "sbyte",
            AbiKind.U8 => "byte",
            AbiKind.I16 => "short",
            AbiKind.U16 => "ushort",
            AbiKind.I32 => "int",
            AbiKind.U32 => "uint",
            AbiKind.I64 => "long",
            AbiKind.U64 => "ulong",
            AbiKind.USize => "nuint",
            AbiKind.ISize => "nint",
            AbiKind.F32 => "float",
            AbiKind.F64 => "double",
            AbiKind.Opaque => "nint",
            AbiKind.StringView => "string",
            AbiKind.Callback => "nint",
            AbiKind.ArrayView => "nint",
            AbiKind.Vector => "nint",
            AbiKind.Shared => "nint",
            AbiKind.MapView => "nint",
            _ => "nint",
        };

    public static string CSharpTableType(AbiKind kind) =>
        kind switch
        {
            // Managed bool returns are normalized to 0/1; the native side only guarantees
            // the low byte of the return register, so read it as a byte and compare.
            AbiKind.Bool => "byte",
            AbiKind.Opaque => "void*",
            AbiKind.StringView => "global::Hosihikari.Binding.Abi.StringView",
            AbiKind.ArrayView => "global::Hosihikari.Binding.Abi.ArrayView",
            AbiKind.Vector => "nint",
            AbiKind.Shared => "global::Hosihikari.Binding.Abi.SharedHandleData",
            AbiKind.MapView => "global::Hosihikari.Binding.Abi.ArrayView",
            _ => CSharpType(kind),
        };

    public static string CSharpParameterType(AbiParameter parameter) =>
        parameter.IsMap
            ? $"global::System.Collections.Generic.Dictionary<{CSharpMapKeyType(parameter.MapKeyKind)}, {CSharpMapValueType(parameter)}>"
            : parameter.Kind switch
            {
                AbiKind.StringView => "string",
                AbiKind.Opaque => parameter.WrapperType is not null && parameter.IsPointer
                    ? parameter.WrapperType + "?"
                    : parameter.WrapperType ?? "nint",
                AbiKind.Shared => "global::Hosihikari.Binding.Abi.SharedHandle?",
                _ => CSharpType(parameter.Kind),
            };

    public static string CSharpMapKeyType(AbiKind kind) =>
        kind switch
        {
            AbiKind.StringView => "string",
            AbiKind.Opaque => "nint",
            _ => CSharpType(kind),
        };

    public static string CSharpMapValueType(AbiParameter parameter) =>
        parameter.MapValueKind switch
        {
            AbiKind.StringView => "string",
            AbiKind.Opaque => parameter.MapValueOwnership == ArrayElementOwnership.None
                ? "nint"
                : parameter.MapValueWrapperType!,
            _ => CSharpType(parameter.MapValueKind),
        };

    public static string CSharpPropertyType(AbiKind kind) =>
        kind switch
        {
            AbiKind.StringView => "string",
            AbiKind.Opaque => "nint",
            _ => CSharpType(kind),
        };

    public static string CppParameterType(AbiParameter parameter) =>
        parameter.Kind switch
        {
            AbiKind.Opaque => "void*",
            AbiKind.StringView => "const char*, std::size_t",
            _ => CppType(parameter.Kind),
        };

    public static bool IsStringViewType(string? canonical)
    {
        if (canonical is null)
        {
            return false;
        }

        if (StripTopLevelQualifiers(canonical).EndsWith("*", StringComparison.Ordinal))
        {
            return false;
        }

        var normalized = NormalizeStandardTypeSpelling(NormalizeTypeName(canonical));
        return string.Equals(normalized, "std::basic_string_view<char>", StringComparison.Ordinal)
            || string.Equals(normalized, "std::string_view", StringComparison.Ordinal);
    }

    internal static bool IsStringType(string canonical)
    {
        if (StripTopLevelQualifiers(canonical).EndsWith("*", StringComparison.Ordinal))
        {
            return false;
        }

        var normalized = NormalizeStandardTypeSpelling(NormalizeTypeName(canonical));
        // A path container forwards nothing to the string it wraps (no data()/size()), so
        // the string accessors do not apply to it.
        if (normalized.StartsWith("Core::PathBuffer<", StringComparison.Ordinal))
        {
            return false;
        }

        return string.Equals(normalized, "std::basic_string<char>", StringComparison.Ordinal)
            || string.Equals(normalized, "std::string", StringComparison.Ordinal);
    }

    /// <summary>
    /// Symbol records spell default template arguments explicitly, for example
    /// <c>std::basic_string&lt;char,std::char_traits&lt;char&gt;,std::allocator&lt;char&gt;&gt;</c>.
    /// They denote the same type as the shortened header spelling.
    /// </summary>
    private static string NormalizeStandardTypeSpelling(string type)
    {
        var compact = type.Replace(" ", "", StringComparison.Ordinal);
        return compact switch
        {
            "std::basic_string<char,std::char_traits<char>,std::allocator<char>>" =>
                "std::basic_string<char>",
            "std::basic_string_view<char,std::char_traits<char>>" => "std::basic_string_view<char>",
            _ => compact,
        };
    }

    private static string NormalizeTypeName(string canonical)
    {
        var text = StripTopLevelQualifiers(canonical);
        while (
            text.EndsWith("&", StringComparison.Ordinal)
            || text.EndsWith("*", StringComparison.Ordinal)
        )
        {
            text = StripTopLevelQualifiers(text[..^1].TrimEnd());
        }

        return text;
    }

    /// <summary>
    /// True when the top-level type is a pointer (as opposed to a value or reference).
    /// <see cref="NormalizeTypeName"/> strips both <c>*</c> and <c>&amp;</c>, so optional
    /// parsing alone cannot tell <c>std::optional&lt;T&gt; *</c> from <c>std::optional&lt;T&gt; &amp;</c>.
    /// </summary>
    private static bool HasTopLevelPointer(string canonical) =>
        StripTopLevelQualifiers(canonical).TrimEnd().EndsWith("*", StringComparison.Ordinal);

    /// <summary>The symbol demangler writes a space after template commas; the IR ids do not.</summary>
    internal static string CompactTemplateName(string name) =>
        System.Text.RegularExpressions.Regex.Replace(name, @",\s+", ",");

    internal static string StripTopLevelQualifiers(string canonical)
    {
        var text = canonical.Trim();
        var changed = true;
        while (changed)
        {
            changed = false;
            if (text.StartsWith("const ", StringComparison.Ordinal))
            {
                text = text["const ".Length..].TrimStart();
                changed = true;
            }

            if (text.StartsWith("volatile ", StringComparison.Ordinal))
            {
                text = text["volatile ".Length..].TrimStart();
                changed = true;
            }

            if (text.EndsWith(" const", StringComparison.Ordinal))
            {
                text = text[..^" const".Length].TrimEnd();
                changed = true;
            }

            if (text.EndsWith(" volatile", StringComparison.Ordinal))
            {
                text = text[..^" volatile".Length].TrimEnd();
                changed = true;
            }

            // A qualifier on a pointer itself is spelled without a space (`T*const`); drop
            // it so the caller still sees the pointer.
            if (
                text.EndsWith("const", StringComparison.Ordinal)
                && text.Length > "const".Length
                && text[^("const".Length + 1)] is '*' or '&'
            )
            {
                text = text[..^"const".Length];
                changed = true;
            }

            if (
                text.EndsWith("volatile", StringComparison.Ordinal)
                && text.Length > "volatile".Length
                && text[^("volatile".Length + 1)] is '*' or '&'
            )
            {
                text = text[..^"volatile".Length];
                changed = true;
            }
        }

        return text;
    }

    /// <summary>
    /// True for the one shape known to leave an unresolved import: a static helper on a
    /// template instance whose inline body takes the address of another template's static
    /// member. `ParamTraitsBase<T>::parseFn` returns `&CommandRegistry::parse<T>`, and the
    /// carrier instantiates that only for its own types, never exporting it.
    /// </summary>
    private static bool IsUninstantiatedTemplateMember(MemberRecord method) =>
        method.Name == "parseRule"
        && method.DeclarationId.Contains("ParamTraitsBase<", StringComparison.Ordinal);

    /// <summary>
    /// The carrier never instantiates <c>CommandRegistry::parse&lt;T&gt;</c> for these
    /// command parameter types, so the prelinked runtime import library has no symbol for
    /// the parser that <c>ParamTraitsBase&lt;T&gt;::parseFn</c> returns.
    /// </summary>
    private static readonly string[] UninstantiatedParserTypes =
    [
        "CommandOperator",
        "CommandCompareOperator",
    ];

    private static bool IsUnavailableParserMember(MemberRecord method) =>
        method.Name == "parseFn"
        && method.DeclarationId.Contains("ParamTraitsBase<", StringComparison.Ordinal)
        && UninstantiatedParserTypes.Any(type =>
            method.DeclarationId.Contains("<" + type + ">", StringComparison.Ordinal)
        );

    /// <summary>
    /// Member bodies the carrier ships in a form that cannot be instantiated by the shim.
    /// <c>BidirectionalUnorderedMap</c>'s accessors index a const map through the mutating
    /// <c>operator[]</c>, and <c>VectorBase</c>'s const subscript casts the const <c>this</c>
    /// to its derived type. Both are rejected by the standard library and the language.
    /// </summary>
    private static bool IsUncompilableInlineBody(MemberRecord method) =>
        (
            method.DeclarationId.Contains("BidirectionalUnorderedMap<", StringComparison.Ordinal)
            && method.Name is "operator[]" or "operator()"
        )
        // The vector bases' const subscript casts its const this to the derived type, and
        // cross is constrained to plain arithmetic elements, which the projected
        // instantiations (vector element types, integer bases) do not meet.
        || (
            method.DeclarationId.StartsWith("levilamina:ll::math::", StringComparison.Ordinal)
            && method.Name is "operator[]" or "cross"
        )
        || (
            method.DeclarationId.Contains("CommutativeGroup<", StringComparison.Ordinal)
            // The compound assignment operators live on the derived arithmetic classes only.
            && method.Name is "operator+=" or "operator-=" or "operator*=" or "operator/="
        );

    /// <summary>
    /// True when <c>ParamTraits&lt;T&gt;</c> replaces a <c>ParamTraitsBase&lt;T&gt;</c>
    /// member with its own definition. The base body is then not meant to be instantiated:
    /// <c>ParamTraitsBase&lt;RuntimeSoftEnum&gt;::parseFn</c> would instantiate
    /// <c>CommandRegistry::parse&lt;RuntimeSoftEnum&gt;</c>, whose body fails the parser
    /// static assertion. The derived member stays projectable on its own.
    /// </summary>
    private static bool IsOverriddenBaseMember(
        DeclarationRecord declaration,
        MemberRecord member,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, List<MemberRecord>> membersByDeclaration
    )
    {
        const string basePrefix = "ParamTraitsBase<";
        if (
            member.Kind != "method"
            || member.Name != "parseFn"
            || !declaration.QualifiedName.Contains(basePrefix, StringComparison.Ordinal)
        )
        {
            return false;
        }

        var derivedName = declaration.QualifiedName.Replace(
            basePrefix,
            "ParamTraits<",
            StringComparison.Ordinal
        );
        return declarationsByQualifiedName.TryGetValue(derivedName, out var derived)
            && membersByDeclaration.TryGetValue(derived.Id, out var derivedMembers)
            && derivedMembers.Any(candidate =>
                candidate.Kind == "method"
                && string.Equals(candidate.Name, member.Name, StringComparison.Ordinal)
            );
    }

    private static bool HasExportedSymbol(DeclarationRecord declaration, MemberRecord member) =>
        member.Inline
        || HasExportAttribute(declaration.Attributes)
        || HasExportAttribute(member.Attributes)
        || HasExportMacro(declaration.Macros)
        || HasExportMacro(member.Macros);

    private static bool HasExportAttribute(IEnumerable<AttributeInfo> attributes) =>
        attributes.Any(attribute =>
            attribute.Name.Equals("dllexport", StringComparison.OrdinalIgnoreCase)
            || attribute.Name.Equals("dllimport", StringComparison.OrdinalIgnoreCase)
        );

    private static bool HasExportMacro(IEnumerable<MacroUseInfo> macros) =>
        macros.Any(macro =>
            macro.Name
                is "LLAPI"
                    or "LLNDAPI"
                    or "LLCAPI"
                    or "MCAPI"
                    or "MCNAPI"
                    or "ENDSTONE_EVENT"
        );

    // MCNAPI is the carrier's "known but not exported" marker. Such a member has a
    // mangled name, but the server never exports it: a prelink against the pinned
    // runtime data resolves 2 of 27,673 MCNAPI names against 3,871 of 4,183 MCAPI
    // names, so planning a call would only produce a function that fails at run time.
    internal const string UnavailableMemberReason =
        "the carrier annotates this member MCNAPI, so the run time does not export it";

    internal const string UnexportedMemberReason =
        "the carrier declares this member but the export set does not carry it";

    internal const string VirtualMirrorMemberReason =
        "the carrier exports only the virtual form of this member; call it through the vtable";

    internal static bool HasUnavailableAnnotation(MemberRecord member) =>
        member.Macros.Any(macro => string.Equals(macro.Name, "MCNAPI", StringComparison.Ordinal));

    /// <summary>
    /// Members the carrier declares but never exports, taken from the check-in list beside this
    /// file. Keyed to <c>Class::method</c>; only the <c>absent</c> rows refuse, because a
    /// <c>signature</c> row has a same-named export that may still link and a <c>spelling</c>
    /// row is a virtual mirror the vtable already reaches.
    /// </summary>
    private static readonly Lazy<Dictionary<string, string>> UnexportedMembers = new(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "unexported-levilamina.txt");
        var known = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return known;
        }

        foreach (var line in File.ReadLines(path))
        {
            var columns = line.Split('\t');
            if (columns.Length < 2)
            {
                continue;
            }

            // The row is a demangled signature. Return and parameter types also carry `A::b`
            // heads, but the member is the last `::` segment before the parameter list (the
            // only parenthesis before it is a `__declspec(...)` attribute). The key keeps
            // just the leaf class — lookups go through `LeafName`
            // (`ServerTelemetryData::operator=`, not `Social::Events::ServerTelemetryData::operator=`).
            var text = columns[1];
            while (text.StartsWith("__declspec(", StringComparison.Ordinal))
            {
                var close = text.IndexOf(')');
                if (close < 0)
                {
                    break;
                }
                text = text[(close + 1)..].TrimStart();
            }
            var head = text.Split('(')[0];
            var separator = head.LastIndexOf("::", StringComparison.Ordinal);
            if (separator > 0)
            {
                var member = head[(separator + 2)..];
                var classPart = head[..separator];
                var leafMatch = System.Text.RegularExpressions.Regex.Match(
                    classPart,
                    @"([A-Za-z_]\w*)\s*$"
                );
                if (leafMatch.Success)
                {
                    known[$"{leafMatch.Groups[1].Value}::{member}"] = columns[0];
                }
            }
        }

        return known;
    });

    /// <summary>
    /// True when the carrier's own export set lacks this member. A demangled signature carries
    /// fully expanded types, so the list is indexed by <c>Class::method</c> — coarse enough that
    /// an overload with one exported sibling is refused too, which is the safe direction.
    /// </summary>
    internal static bool IsUnexported(string classCppName, string memberName, string? surface) =>
        IsThisCarrier(surface) && UnexportedKind(classCppName, memberName) == "absent";

    /// <summary>
    /// The list is taken against one carrier's export set, so a surface built on a different
    /// carrier must not apply it. `Actor` and friends only collide by name; Endstone's library
    /// exports members LeviLamina does not.
    /// </summary>
    /// <summary>
    /// The synthesised readers on <c>ll::command::ParamStorageType</c>: member name, the
    /// variant index it reads, and the type behind that index. The names are plain because a
    /// C# caller gets nothing from `get&lt;N&gt;`; the shim spells the template.
    /// </summary>
    internal static readonly (string Member, int Index, string Type)[] ParamStorageIndices =
    [
        ("get_int", 0, "int"),
        ("get_bool", 1, "bool"),
        ("get_float", 2, "float"),
        ("get_string", 4, "std::basic_string<char>"),
    ];

    private static bool IsThisCarrier(string? surface) =>
        string.Equals(surface, "levilamina", StringComparison.Ordinal);

    /// <summary>
    /// True when the only miss is a <c>$</c> non-virtual mirror of a virtual function. The
    /// vtable already reaches the real one, so a stub is the right shape: calling the mirror
    /// would not link.
    /// </summary>
    internal static bool IsVirtualMirror(string classCppName, string memberName, string? surface) =>
        IsThisCarrier(surface) &&
        UnexportedKind(classCppName, memberName) == "spelling";

    private static string? UnexportedKind(string classCppName, string memberName)
    {
        var leafClass = LeafName(classCppName);
        return UnexportedMembers.Value.TryGetValue($"{leafClass}::{memberName}", out var kind)
            ? kind
            : null;
    }

    /// <summary>
    /// The class name inside a spelling that may carry a namespace or a specialization.
    /// </summary>
    private static string LeafName(string spelling)
    {
        var head = spelling.Split('(')[0].Split('<')[0];
        var separator = head.LastIndexOf("::", StringComparison.Ordinal);
        return separator < 0 ? head : head[(separator + 2)..];
    }

    /// <summary>
    /// A spelling and every class argument nested in it, outermost first — a member stored as
    /// <c>unordered_map&lt;K, V&gt;</c> still destroys <c>V</c>.
    /// </summary>
    private static IEnumerable<string> SpellingsInside(string spelling)
    {
        yield return spelling;
        var open = spelling.IndexOf('<');
        if (open < 0 || !spelling.EndsWith('>'))
        {
            yield break;
        }

        var inner = spelling[(open + 1)..^1];
        var depth = 0;
        var from = 0;
        for (var index = 0; index <= inner.Length; index++)
        {
            if (index < inner.Length)
            {
                depth += inner[index] switch { '<' => 1, '>' => -1, _ => 0 };
                if (depth != 0 || inner[index] != ',')
                {
                    continue;
                }
            }

            var part = inner[from..index].Trim();
            if (part.Length > 0)
            {
                foreach (var nested in SpellingsInside(part))
                {
                    yield return nested;
                }
            }

            from = index + 1;
        }
    }

    internal static string NormalizeTemplateTypeName(string value) => NormalizeTypeName(value);

    internal static bool IsFundamentalTemplateArgument(string type) =>
        TryMapFundamental(type, out _) || IsScalarAliasType(type);

    internal static bool IsStandardOrThirdPartyType(string type) =>
        type.StartsWith("std::", StringComparison.Ordinal)
        || type.StartsWith("gsl::", StringComparison.Ordinal)
        || type.StartsWith("fmt::", StringComparison.Ordinal)
        || type.StartsWith("entt::", StringComparison.Ordinal)
        || type.StartsWith("nonstd::", StringComparison.Ordinal)
        || type.StartsWith("expected_lite::", StringComparison.Ordinal)
        || type.StartsWith("boost::", StringComparison.Ordinal)
        || type.StartsWith("cereal::", StringComparison.Ordinal)
        || type.StartsWith("phmap::", StringComparison.Ordinal)
        || type.StartsWith("magic_enum::", StringComparison.Ordinal)
        || type.StartsWith("type_safe::", StringComparison.Ordinal);

    internal static bool IsLiteralTemplateArgument(string text)
    {
        var value = text.Trim();
        if (value is "true" or "false" or "nullptr" or "NULL")
        {
            return true;
        }

        value = value.TrimStart('-', '+');
        if (value.Length == 0)
        {
            return false;
        }

        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return value.Length > 2 && value.Skip(2).All(Uri.IsHexDigit);
        }

        return value.All(current =>
            char.IsDigit(current) || current is '.' or 'U' or 'u' or 'L' or 'l' or 'F' or 'f'
        );
    }

    internal static string? ExtractTemplateArguments(string type)
    {
        var open = type.IndexOf('<');
        if (open < 0)
        {
            return null;
        }

        var depth = 0;
        for (var index = open; index < type.Length; index++)
        {
            if (type[index] == '<')
            {
                depth++;
            }
            else if (type[index] == '>')
            {
                depth--;
                if (depth == 0)
                {
                    return index == type.Length - 1 ? type[(open + 1)..index] : null;
                }
            }
        }

        return null;
    }

    internal static IEnumerable<string> SplitTemplateArguments(string inner)
    {
        if (inner.Length == 0)
        {
            yield break;
        }

        var depth = 0;
        var start = 0;
        for (var index = 0; index < inner.Length; index++)
        {
            var current = inner[index];
            if (current == '<')
            {
                depth++;
            }
            else if (current == '>')
            {
                depth--;
            }
            else if (current == ',' && depth == 0)
            {
                yield return inner[start..index].Trim();
                start = index + 1;
            }
        }

        yield return inner[start..].Trim();
    }

    private static bool IsScalarAliasType(string type) =>
        type
            is "uint8"
                or "uint16"
                or "uint32"
                or "uint64"
                or "int8"
                or "int16"
                or "int32"
                or "int64"
                or "uchar"
                or "ushort"
                or "uint"
                or "ulong"
                or "ulonglong"
                or "schar"
                or "ssize_t"
                or "intptr_t"
                or "uintptr_t"
                or "wchar_t"
                or "char8_t"
                or "char16_t"
                or "char32_t";

    private static bool HasAbstractTemplateArgument(
        DeclarationRecord declaration,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        HashSet<string> abstractDeclarationIds
    )
    {
        if (declaration.Template is null)
        {
            return false;
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var argument in declaration.Template.Arguments)
        {
            if (string.Equals(argument.Kind, "pack", StringComparison.Ordinal))
            {
                foreach (var part in PackArgumentParts(argument.Value))
                {
                    if (
                        IsAbstractTemplateType(
                            part,
                            declarationsByQualifiedName,
                            abstractDeclarationIds,
                            visited
                        )
                    )
                    {
                        return true;
                    }
                }
            }
            else if (
                string.Equals(argument.Kind, "type", StringComparison.Ordinal)
                && IsAbstractTemplateType(
                    argument.Value,
                    declarationsByQualifiedName,
                    abstractDeclarationIds,
                    visited
                )
            )
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAbstractTemplateType(
        string value,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        HashSet<string> abstractDeclarationIds,
        HashSet<string> visited
    )
    {
        var type = NormalizeTypeName(value);
        if (string.IsNullOrWhiteSpace(type) || !visited.Add(type))
        {
            return false;
        }

        if (declarationsByQualifiedName.TryGetValue(type, out var declaration))
        {
            if (abstractDeclarationIds.Contains(declaration.Id))
            {
                return true;
            }

            if (declaration.Template is not null)
            {
                foreach (var argument in declaration.Template.Arguments)
                {
                    if (
                        string.Equals(argument.Kind, "type", StringComparison.Ordinal)
                        && IsAbstractTemplateType(
                            argument.Value,
                            declarationsByQualifiedName,
                            abstractDeclarationIds,
                            visited
                        )
                    )
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        if (!IsStandardOrThirdPartyType(type))
        {
            return false;
        }

        var inner = ExtractTemplateArguments(type);
        if (inner is null)
        {
            return false;
        }

        return SplitTemplateArguments(inner)
            .Any(part =>
                IsAbstractTemplateType(
                    part,
                    declarationsByQualifiedName,
                    abstractDeclarationIds,
                    visited
                )
            );
    }

    private static bool HasInaccessibleTemplateArgument(DeclarationRecord declaration) =>
        declaration.Template?.Arguments.Any(argument =>
            argument.Accessible.HasValue && !argument.Accessible.Value
        ) ?? false;

    // A class template has no layout of its own; the shim only compiles when the argument
    // is spelled by its own name it is written with. An incomplete argument is one the
    // header set never defines, so `sizeof` and the member bodies fail. An argument that is
    // itself an instantiation is complete as a type — its own layout is never asked for —
    // and naming it expands correctly, so only a bare record argument can break the build.
    private static bool HasBareIncompleteTemplateArgument(DeclarationRecord declaration) =>
        declaration.Template?.Arguments.Any(argument =>
            argument.Complete.HasValue
            && !argument.Complete.Value
            && !IsStandardOrThirdPartyType(NormalizeTypeName(argument.Value))
            && !NormalizeTypeName(argument.Value).Contains('<')
        )
        ?? false;

    private static bool AreTemplateArgumentsUsable(
        DeclarationRecord declaration,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName
    )
    {
        if (declaration.Template is null)
        {
            return true;
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var argument in declaration.Template.Arguments)
        {
            if (string.Equals(argument.Kind, "pack", StringComparison.Ordinal))
            {
                foreach (var part in PackArgumentParts(argument.Value))
                {
                    if (!IsUsableTemplateType(part, declarationsByQualifiedName, visited))
                    {
                        return false;
                    }
                }
            }
            else if (
                string.Equals(argument.Kind, "type", StringComparison.Ordinal)
                && !IsUsableTemplateType(argument.Value, declarationsByQualifiedName, visited)
            )
            {
                return false;
            }
        }

        return true;
    }

    internal static IEnumerable<string> PackArgumentParts(string value)
    {
        var inner = ExtractTemplateArguments(value);
        return inner is null ? [value] : SplitTemplateArguments(inner);
    }

    /// <summary>
    /// Every type name a spelling mentions, including the parts of its template arguments:
    /// <c>ll::TypedStorageImpl&lt;8, 24, std::vector&lt;ChunkPos&gt;&gt;</c> yields the wrapper,
    /// the vector, and the element. Wrappers are kept so the caller can resolve them too.
    /// </summary>
    internal static IEnumerable<string> TypeMentions(string? canonical)
    {
        if (string.IsNullOrWhiteSpace(canonical))
        {
            yield break;
        }

        var text = StripTopLevelQualifiers(canonical);
        foreach (var part in System.Text.RegularExpressions.Regex.Split(text, @"[,<>]"))
        {
            var name = NormalizeTypeName(part);
            if (
                !string.IsNullOrWhiteSpace(name)
                && !IsFundamentalTemplateArgument(name)
                && !IsLiteralTemplateArgument(name)
            )
            {
                yield return name;
            }
        }
    }

    private static bool IsUsableTemplateType(
        string value,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        HashSet<string> visited
    )
    {
        var type = NormalizeTypeName(value);
        if (string.IsNullOrWhiteSpace(type))
        {
            return false;
        }

        if (IsFundamentalTemplateArgument(type) || IsLiteralTemplateArgument(type))
        {
            return true;
        }

        if (!visited.Add(type))
        {
            return true;
        }

        if (declarationsByQualifiedName.TryGetValue(type, out var declaration))
        {
            if (declaration.Template is not null)
            {
                foreach (var argument in declaration.Template.Arguments)
                {
                    if (
                        string.Equals(argument.Kind, "type", StringComparison.Ordinal)
                        && !IsUsableTemplateType(
                            argument.Value,
                            declarationsByQualifiedName,
                            visited
                        )
                    )
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        if (IsStandardOrThirdPartyType(type))
        {
            var inner = ExtractTemplateArguments(type);
            if (inner is null)
            {
                return true;
            }

            foreach (var part in SplitTemplateArguments(inner))
            {
                if (!IsUsableTemplateType(part, declarationsByQualifiedName, visited))
                {
                    return false;
                }
            }

            return true;
        }

        return false;
    }

    private static bool HasMsvcInternalTypeName(string text) =>
        text.Contains("std::_", StringComparison.Ordinal);

    private static bool HasUnnameableTypeName(string text) =>
        text.Contains("(lambda at ", StringComparison.Ordinal)
        || text.Contains("<lambda", StringComparison.Ordinal)
        || text.Contains("type-parameter-", StringComparison.Ordinal);

    /// <summary>
    /// Namespace-level comparison operators have no C# operator form, so they surface as
    /// static methods. Other operators stay unprojected.
    /// </summary>
    private static string? OperatorMethodName(string name) =>
        name switch
        {
            "operator==" => "operator_equal",
            "operator!=" => "operator_not_equal",
            "operator<" => "operator_less",
            "operator<=" => "operator_less_equal",
            "operator>" => "operator_greater",
            "operator>=" => "operator_greater_equal",
            _ => null,
        };

    private static bool IsValidCppQualifiedName(string qualifiedName)
    {
        if (
            string.IsNullOrWhiteSpace(qualifiedName)
            || qualifiedName.Contains("...", StringComparison.Ordinal)
            || qualifiedName.Contains("decltype", StringComparison.Ordinal)
            || qualifiedName.Contains("auto", StringComparison.Ordinal)
            || qualifiedName.Contains("__attribute", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var parts = TypeNames.SplitQualifiedName(qualifiedName);
        if (parts.Count == 0)
        {
            return false;
        }

        foreach (var part in parts)
        {
            if (!IsValidCppNamePart(part))
            {
                return false;
            }
        }

        return true;
    }

    // Bedrock::Result<T, std::error_code> is printed as Bedrock::Result<T> in signatures
    // because clang suppresses defaulted template arguments. The short spelling reaches the
    // full dependency record, which carries the layout and the destructor symbol.
    private static string? ShortDefaultedResultSpelling(string qualifiedName)
    {
        const string prefix = "Bedrock::Result<";
        if (
            !qualifiedName.StartsWith(prefix, StringComparison.Ordinal)
            || !qualifiedName.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return null;
        }

        var arguments = SplitTopLevelTemplateArguments(qualifiedName[prefix.Length..^1]);
        return arguments.Count == 2 && arguments[1] == "std::error_code"
            ? prefix + arguments[0] + ">"
            : null;
    }

    private static List<string> SplitTopLevelTemplateArguments(string text)
    {
        var arguments = new List<string>();
        var depth = 0;
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            switch (text[index])
            {
                case '<':
                    depth++;
                    break;
                case '>':
                    depth--;
                    break;
                case ',' when depth == 0:
                    arguments.Add(text[start..index].Trim());
                    start = index + 1;
                    break;
            }
        }

        arguments.Add(text[start..].Trim());
        return arguments;
    }

    private static bool IsValidCppNamePart(string part)
    {
        var index = 0;
        if (!ReadCppIdentifier(part, ref index))
        {
            return false;
        }

        if (index == part.Length)
        {
            return true;
        }

        if (part[index] != '<')
        {
            return false;
        }

        var depth = 0;
        for (; index < part.Length; index++)
        {
            var current = part[index];
            if (current == '<')
            {
                depth++;
                continue;
            }

            if (current == '>')
            {
                if (depth == 0)
                {
                    return false;
                }

                depth--;
                continue;
            }

            if (depth == 0)
            {
                return false;
            }

            // A template argument may be a function type: function_traits<void (T)>.
            if (current is '(' or ')')
            {
                continue;
            }

            if (
                current
                is '{'
                    or '}'
                    or '['
                    or ']'
                    or '"'
                    or '\''
                    or ';'
                    or '='
                    or '@'
                    or '\\'
                    or '#'
                    or '?'
                    or '!'
                    or '%'
                    or '^'
                    or '|'
                    or '~'
                    or '`'
            )
            {
                return false;
            }

            if (
                !(
                    char.IsLetterOrDigit(current)
                    || current is '_' or ':' or ',' or ' ' or '*' or '&' or '-' or '+' or '.'
                )
            )
            {
                return false;
            }
        }

        return depth == 0;
    }

    private static bool ReadCppIdentifier(string text, ref int index)
    {
        if (index >= text.Length || (text[index] != '_' && !char.IsLetter(text[index])))
        {
            return false;
        }

        index++;
        while (index < text.Length && (text[index] == '_' || char.IsLetterOrDigit(text[index])))
        {
            index++;
        }

        return true;
    }

    private static bool IsNativeSourceAvailable(string? nativeRoot, string sourceFile)
    {
        if (string.IsNullOrWhiteSpace(nativeRoot) || string.IsNullOrWhiteSpace(sourceFile))
        {
            return false;
        }

        var normalized = sourceFile.Replace('\\', '/');
        if (Path.IsPathRooted(normalized) && File.Exists(normalized))
        {
            return true;
        }

        var fullPath = Path.GetFullPath(Path.Combine(nativeRoot, normalized.TrimStart('/')));
        return File.Exists(fullPath);
    }

    /// <summary>
    /// Entries whose carrier declaration cannot be compiled by the shim even though the IR
    /// records it. The names are the generated shim entries: a surface is regenerated from
    /// one IR, whose ids the names hash, so an entry stays exact for that IR. Each one names
    /// the defect the carrier headers carry.
    /// </summary>
    private static readonly Dictionary<string, string> UnprojectableShimEntries = new(
        StringComparer.Ordinal
    )
    {
        // Floor: destructor implicitly deleted because its anonymous union stores a
        // TypedStorage of a non-trivially destructible record.
        ["hs_destroy_8c18c52a"] = "the destructor is deleted by the anonymous union member",
        // br::worldgen::StructureTemplateBlockPalette: destructor implicitly deleted through
        // its stored data member.
        ["hs_destroy_718d1d5d"] = "the destructor is deleted by a stored member",
        // UniqueTagPtr::operator unique_ptr: the header spells the conversion target without
        // its namespace, so the shim cannot name the return type.
        ["hs_method_ecf3d370"] = "the conversion operator's target type is spelled unqualified",
        // ItemDescriptor::fromTag: returns a record whose copy constructor is deleted.
        ["hs_method_14250033"] = "the returned record is not copy constructible",
        // LegacyStructureTemplate::/StructureTemplate::$randomPalette: the returned palette
        // record has a deleted destructor, so the by-value return cannot be cleaned up.
        ["hs_method_5e60fb6f"] = "the returned record has a deleted destructor",
        ["hs_method_a1f32c49"] = "the returned record has a deleted destructor",
        // GraphicsOverrideParameterPacketPayload, Social::Events::Event and
        // StructureTemplatePool: the merged headers declare the constructor with parameter
        // types that no longer match the recorded signature.
        ["hs_method_fcad7359"] = "the carrier header declares a different constructor signature",
        ["hs_create_3161f292"] = "the carrier header declares a different constructor signature",
        ["hs_method_40588024"] = "the carrier header declares a different constructor signature",
        ["hs_create_df3e8985"] = "the carrier header declares a different constructor signature",
        ["hs_method_2e4051bf"] = "the carrier header declares a different constructor signature",
        ["hs_create_291755cc"] = "the carrier header declares a different constructor signature",
        // FlushableEnv: the director has to default-construct the base, which the header
        // declares deleted.
        ["hs_director_f609f153"] = "the base class has no default constructor",
        // IScreenCapabilities: the pure method's return type is a typeid_t with no conversion
        // to the integer the shim bridges through.
        ["hs_director_b4b57a14"] = "the virtual method's return type cannot cross the ABI",
        // EditorServerPersistenceService::_handleGroupItemChange: takes a StackRefResult<T> by
        // non-const reference, which a shared handle cannot stand in for.
        ["hs_method_270037c9"] = "the reference wrapper parameter cannot be mutated in place",
        // Connector::$setConnectedResolvedExperienceInfo / FeatureTypeFactory::addSupportedSchema:
        // the optional payload's type belongs to an excluded header, so its traits cannot be
        // instantiated.
        ["hs_method_7ff38818"] = "the optional payload type is not complete",
        ["hs_method_187f989b"] = "the optional payload type is not complete",
        // DebuggerDiagnosticsPublishToFile::publishStats: the vector element type is not
        // complete where the container is built.
        ["hs_method_d0030bbe"] = "the vector element type is not complete",
        // PlayerDimensionTransferManager::$ctor: the unique_ptr payload type is not complete.
        ["hs_method_9f67f279"] = "the unique_ptr payload type is not complete",
        // WeakRef<EntityContext> construction through StackResultStorageEntity: the carrier's
        // WeakStorage has no matching constructor.
        ["hs_create_0a640134"] = "the weak storage has no matching constructor",
        // Bedrock::UniqueOwnerPointer<TimeMarker>: the carrier's enable-non-owner base has no
        // matching constructor.
        ["hs_create_44791be4"] = "the carrier's owner-reference base has no matching constructor",
        // IContentAccessibilityProvider: the director cannot satisfy the pure interface.
        ["hs_director_6a20629c"] = "the director cannot implement the interface",
        ["hs_director_435ccb53"] = "the director cannot implement the interface",
        // MovePriorityQueue<DelayRequest>::pop: the element type is not copy assignable, which
        // the heap algorithms require.
        ["hs_method_58492d78"] = "the queue element type is not copy assignable",
        ["hs_method_0b3013a5"] = "the queue element type is not copy assignable",
        // An unordered_map return whose value type is not complete.
        ["hs_method_89f36f8f"] = "the map value type is not complete",
        ["hs_method_889cc3f2"] = "the map value type is not complete",
        ["hs_method_c146fcba"] = "the map value type is not complete",
        // Editor::Cursor::ServerCursorService::$listenForCursorPositionChanges: the callback's
        // argument types belong to an excluded header.
        ["hs_method_3bcf8063"] = "the callback argument types are not complete",
        // Bedrock::UniqueOwnerPointer<WorldClock>: the carrier's owner-reference base has no
        // matching constructor.
        ["hs_create_ae0f47c4"] = "the carrier's owner-reference base has no matching constructor",
        // Map view returns whose value type is a stored record the shim would have to copy.
        ["hs_method_697418e9"] = "the map value type is not copy constructible",
        ["hs_method_24cfc13f"] = "the map value type is not copy constructible",
        ["hs_method_21fce9c8"] = "the map value type is not copy constructible",
        // Classes that store a smart pointer to a type their headers only forward-declare;
        // deleting the object instantiates the pointee's destructor.
        //   ClientInstanceEventCoordinator, DBChunkStorage, DBStorage, ParticleProvider.
        ["hs_destroy_b6cfe318"] = "a stored smart pointer's payload type is not complete",
        ["hs_destroy_3a64ca13"] = "a stored smart pointer's payload type is not complete",
        ["hs_destroy_e437f773"] = "a stored smart pointer's payload type is not complete",
        ["hs_destroy_2d747e70"] = "a stored smart pointer's payload type is not complete",
        // CreatorMetadataUtils::generatePropertiesDocumentation: copies a vector of records
        // whose copy constructor the carrier's header declares deleted.
        ["hs_function_19ede451"] = "the vector element type is not copy constructible",
        ["hs_method_a2a26752"] = "the vector element type is not copy constructible",
        // DeserializationChanges, SoundEvent, RootedDirtBlock and SoulTorchBlock: the header
        // only forward-declares HeightDifference / SoundItem / RopeWave, and no shipped header
        // defines them, so a stored vector or unique_ptr cannot be destroyed or copied.
        ["hs_destroy_0acb428d"] = "the stored vector's element type is only forward-declared",
        ["hs_method_40facad0"] = "the stored vector's element type is only forward-declared",
        ["hs_destroy_981d74dc"] = "the stored vector's element type is only forward-declared",
        ["hs_create_dc1e4f71"] = "the stored vector's element type is only forward-declared",
        ["hs_destroy_6fe7d487"] = "the stored pointer's payload type is only forward-declared",
        ["hs_method_87eebb39"] = "the stored pointer's payload type is only forward-declared",
        // RopeSystem and RootedDirtBlock store a RopeWave the header only forward-declares.
        ["hs_destroy_0be746cb"] = "the stored vector's element type is only forward-declared",
        ["hs_method_a31fb5c4"] = "the stored vector's element type is only forward-declared",
        // SubtractiveLightInfo: the unnamed union member is stored in a TypedStorage, so the
        // implicit destructor is deleted.
        ["hs_destroy_0d320c3c"] = "the destructor is deleted by the anonymous union member",
        // LevelChunkEventManagerProxy::$setupRedstoneCircuit: the header's LevelChunkFinalDeleter
        // is an empty struct, so unique_ptr<LevelChunk, LevelChunkFinalDeleter> has no deleter.
        ["hs_method_e0d7016b"] = "the unique_ptr deleter has no call operator",
        ["hs_method_64208135"] = "the unique_ptr deleter has no call operator",
        // br::worldgen::StructureProcessor::bootstrap: deletes a record the header only
        // forward-declares.
        ["hs_method_d10e63cb"] = "can't delete an incomplete type",
        // CommutativeGroup over a record element: the constrained overloads only accept a
        // plain arithmetic element, and the record instantiation converts nothing.
        ["hs_method_098b2869"] =
            "the constrained arithmetic overload does not accept a record element",
        ["hs_method_116e6c8b"] =
            "the constrained arithmetic overload does not accept a record element",
        ["hs_method_3cbd3b20"] =
            "the constrained arithmetic overload does not accept a record element",
        ["hs_method_b6cf728c"] =
            "the constrained arithmetic overload does not accept a record element",
        ["hs_method_2b0711b0"] =
            "the constrained arithmetic overload does not accept a record element",
        ["hs_method_86346342"] =
            "the constrained arithmetic overload does not accept a record element",
        ["hs_method_36e5525b"] =
            "the constrained arithmetic overload does not accept a record element",
        ["hs_method_869bba2d"] =
            "the constrained arithmetic overload does not accept a record element",
        // The TypedStorage copy constructor copies its payload, and the record the map stores
        // has no usable copy constructor.
        ["hs_destroy_2d080348"] = "the stored map's value type is not copy constructible",
        ["hs_method_025267ac"] = "the vector element type is not copy constructible",
        ["hs_method_1b0f2dac"] = "the vector element type is not copy constructible",
        ["hs_method_341b5ec5"] = "the stored map's value type is not copy constructible",
        ["hs_method_b2884b22"] = "the stored map's value type is not copy constructible",
        ["hs_method_b98ba2b2"] = "the stored map's value type is not copy constructible",
        // Bedrock::UniqueOwnerPointer<ParticleProvider>::reset: the payload's destructor needs
        // a type its header only forward-declares.
        ["hs_method_c5192137"] = "the owner pointer's payload type is not complete",
        // A map getter whose value type the carrier declares non-copyable.
        ["hs_method_74920440"] = "the map value type is not copy constructible",
        ["hs_method_879c12e2"] = "the map value type is not copy constructible",
        // PackManifest::setPackSettingsDef: a variant vector alternative is not copyable.
        ["hs_method_6e3d5fa8"] = "a variant alternative is not copy constructible",
        // The same defects as above, reached through sibling members of the same classes.
        ["hs_method_12743457"] = "the unique_ptr deleter has no call operator",
        ["hs_method_e9a89e49"] = "can't delete an incomplete type",
        ["hs_method_61e49ed7"] = "can't delete an incomplete type",
        ["hs_method_19bb8108"] = "the stored vector's element type is not copy constructible",
        ["hs_create_9ae164a5"] = "the vector element type is not copy constructible",
        ["hs_method_6493db4c"] = "the stored map's value type is not copy constructible",
        ["hs_method_5122b786"] = "the stored map's value type is not copy constructible",
        ["hs_method_2c980e0c"] = "the stored map's value type is not copy constructible",
        ["hs_method_317b453a"] = "the unique_ptr deleter has no call operator",
        ["hs_method_dfe78bc6"] = "can't delete an incomplete type",
        ["hs_method_953d6b8c"] = "the stored map's value type is not copy constructible",
        ["hs_method_9947a58a"] = "the stored vector's element type is not copy constructible",
        ["hs_method_45f97df1"] = "the stored map's value type is not copy constructible",
        ["hs_method_40eb2c23"] = "the stored map's value type is not copy constructible",
        ["hs_method_b09a4140"] = "the stored map's value type is not copy constructible",
        ["hs_method_1d4dc3af"] = "the unique_ptr deleter has no call operator",
        ["hs_method_e795a398"] = "can't delete an incomplete type",
        ["hs_create_4cfb3a31"] = "the stored vector's element type is not copy constructible",
        ["hs_method_5e3a3b82"] = "the stored vector's element type is only forward-declared",
        ["hs_method_028c0292"] = "the stored map's value type is not copy constructible",
        ["hs_method_58c00146"] = "the stored map's value type is not copy constructible",
        ["hs_method_2dd85a70"] = "the stored map's value type is not copy constructible",
        ["hs_function_b2af57d6"] = "the unique_ptr deleter has no call operator",
        ["hs_method_4e42c5e9"] = "can't delete an incomplete type",
        ["hs_method_4722eb2a"] = "the stored vector's element type is not copy constructible",
        ["hs_method_a8e5db86"] = "the stored vector's element type is not copy constructible",
        ["hs_create_2461c327"] = "the stored vector's element type is only forward-declared",
        ["hs_method_33426373"] = "the stored map's value type is not copy constructible",
        ["hs_method_38ccb587"] = "the unique_ptr deleter has no call operator",
        ["hs_method_2afb8214"] = "the stored vector's element type is not copy constructible",
        ["hs_method_92fe1d3c"] = "the stored map's value type is not copy constructible",
    };

    /// <summary>
    /// Classes whose every projected member fails for one and the same reason. Adding them
    /// whole beats re-deriving a hash per sibling member on each compile round: these four
    /// store something the carrier never completes (an empty deleter struct, a forward
    /// declaration, a deleted copy constructor), so member after member fails the same way.
    /// </summary>
    private static readonly Dictionary<string, string> UnprojectableClasses = new(
        StringComparer.Ordinal
    )
    {
        ["LevelChunkEventManagerProxy"] = "the unique_ptr deleter has no call operator",
        ["br::worldgen::StructureProcessor"] = "can't delete an incomplete type",
        ["BlockDescriptor"] = "the stored vector's element type is not copy constructible",
        ["JigsawStructureParser"] = "the stored vector's element type is only forward-declared",
        // Each map instantiation is its own class, and every accessor of it copies the map.
        [
            "ll::TypedStorageImpl<8ULL, 64ULL, std::unordered_map<std::basic_string<char>, ActorDefinitionEvent>>"
        ] = "the stored map's value type is not copy constructible",
        [
            "ll::TypedStorageImpl<8ULL, 64ULL, std::unordered_map<std::basic_string<char>, DynamicPropertyDefinition>>"
        ] = "the stored map's value type is not copy constructible",
        [
            "ll::TypedStorageImpl<8ULL, 64ULL, std::unordered_map<std::basic_string<char>, SharedTypes::v1_26_20::BlockDefinition::DeprecatedDefinitionEvent>>"
        ] = "the stored map's value type is not copy constructible",
        // The same four defects again, on the neighbouring class of each.
        ["LevelChunkEventManager"] = "the unique_ptr deleter has no call operator",
        ["br::worldgen::StructurePools"] = "can't delete an incomplete type",
        ["BlockDescriptorSerializer::BlockDescriptorProxy"] =
            "the stored vector's element type is not copy constructible",
        ["Editor::API::EditorServerBindingsModuleFactory"] =
            "the stored vector's element type is only forward-declared",
        [
            "ll::TypedStorageImpl<8ULL, 64ULL, std::unordered_map<std::basic_string<char>, ScriptPackConfiguration>>"
        ] = "the stored map's value type is not copy constructible",
        [
            "ll::TypedStorageImpl<8ULL, 64ULL, std::unordered_map<SharedTypes::v1_21_20::FilterCollectionGroup, SharedTypes::v1_21_20::FilterGroupData>>"
        ] = "the stored map's value type is not copy constructible",
        ["LevelChunkConstants"] = "the unique_ptr deleter has no call operator",
        [
            "ll::TypedStorageImpl<8ULL, 64ULL, std::unordered_map<std::basic_string<char>, ScriptModuleMinecraft::CustomCommandRegistry::PendingRegistrations>>"
        ] = "the stored map's value type is not copy constructible",
        // Confirmed by the compiler on the round that removed the above.
        ["br::worldgen::StructureHeightProvider"] = "can't delete an incomplete type",
        ["dcsctp::TraditionalReassemblyStreams"] =
            "the stored vector's element type is only forward-declared",
        ["BlockComponentFactory"] = "the stored vector's element type is not copy constructible",
        ["LevelChunkBuilderData"] = "the unique_ptr deleter has no call operator",
        ["br::worldgen::StructureCache"] = "can't delete an incomplete type",
        ["Bedrock::UniqueOwnerPointer<PlayerTickManager>"] = "the payload type is not complete",
        ["dcsctp::InterleavedReassemblyStreams"] =
            "the stored vector's element type is only forward-declared",
        [
            "ll::TypedStorageImpl<8ULL, 64ULL, std::unordered_map<std::basic_string<char>, PackSettingValueAndDefault>>"
        ] = "the stored map's value type is not copy constructible",
        ["BlockDefinitionGroup"] = "the stored vector's element type is not copy constructible",
        ["DebuggerStatCollector"] = "the stored vector's element type is not copy constructible",
        // A wrapper class with no destructor of its own: reaching its elements from the map
        // needs one, and the carrier exports none.
        [
            "ll::TypedStorageImpl<8ULL, 64ULL, std::unordered_map<HashedString, ActorAnimationControllerPtr>>"
        ] = "the stored map's element type has no exported destructor",
        [
            "ll::TypedStorageImpl<8ULL, 64ULL, std::unordered_map<HashedString, ActorSkeletalAnimationPtr>>"
        ] = "the stored map's element type has no exported destructor",
    };

    /// <summary>
    /// Both tables were written from LeviLamina link failures. The shim-entry keys are hashes
    /// of member names, so an Endstone member of the same name derives the same key and would
    /// be refused for a reason that may not hold on that carrier.
    /// </summary>
    private static bool IsUnprojectable(AbiFunction function) =>
        IsThisCarrier(function.Surface)
        && (
            UnprojectableShimEntries.ContainsKey(function.CppName)
            || UnprojectableClasses.ContainsKey(function.ClassCppName)
        );

    /// <summary>
    /// True when a field stores a type by value that the surface does not declare. Such a
    /// member makes both the class destructor and its constructor ill-formed: the member's own
    /// lifetime functions need the complete type, and the header that only forward-declares it
    /// never supplies one. A template name, a pointer, and an array are exempt: their
    /// completeness is decided by their arguments or by the callee.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        string,
        string[]
    > SourceLineCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// True when the header declares <paramref name="leafName"/> as a function-template
    /// specialization: either the declaration repeats explicit template arguments or the
    /// declaration keyword marks it a template. Such a declaration cannot be called by its
    /// plain name, because nothing in the call supplies or deduces the arguments.
    /// </summary>
    private static bool RequiresExplicitTemplateArguments(
        string? nativeRoot,
        SourceLocation? source,
        string leafName
    )
    {
        if (
            string.IsNullOrWhiteSpace(nativeRoot)
            || source is null
            || string.IsNullOrWhiteSpace(source.File)
        )
        {
            return false;
        }

        try
        {
            var normalized = source.File.Replace('\\', '/');
            var path = Path.IsPathRooted(normalized)
                ? normalized
                : Path.GetFullPath(Path.Combine(nativeRoot, normalized.TrimStart('/')));
            var lines = SourceLineCache.GetOrAdd(
                path,
                candidate => File.Exists(candidate) ? File.ReadAllLines(candidate) : []
            );

            var index = source.Line - 1;
            if (index < 0 || index >= lines.Length)
            {
                return false;
            }

            // An explicit instantiation declaration spells the arguments itself.
            var declaration = lines[index];
            if (
                declaration.Contains(leafName + "<", StringComparison.Ordinal)
                || declaration.Contains(leafName + " <", StringComparison.Ordinal)
            )
            {
                // A comparison such as `x < y` cannot match: the name precedes the angle.
                return true;
            }

            for (var line = index - 1; line >= 0 && line >= index - 3; line--)
            {
                var text = lines[line].TrimStart();
                if (text.Length == 0)
                {
                    continue;
                }

                return text.StartsWith("template", StringComparison.Ordinal);
            }

            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool TryBuildCreate(
        DeclarationRecord declaration,
        MemberRecord constructor,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlySet<string> destroyableDeclarationIds,
        bool ownsBorrowedString,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        bool linkCarrier,
        bool symbolDispatch,
        VariantRegistry variants,
        out AbiFunction function,
        out string? reason
    )
    {
        function = null!;
        reason = null;
        if (constructor.Signature is null)
        {
            reason = "the constructor signature is unavailable";
            return false;
        }

        if (constructor.Signature.Variadic)
        {
            reason = "variadic constructors are not supported";
            return false;
        }

        if (constructor.Consteval)
        {
            reason = "consteval constructors cannot be called at runtime";
            return false;
        }

        var parameters = new List<AbiParameter>();
        foreach (var parameter in constructor.Signature.Parameters)
        {
            if (
                !TryMapParameter(
                    declaration.Surface,
                    parameter.Name,
                    parameter.Type,
                    declarationsByQualifiedName,
                    declarationNames,
                    destroyableDeclarationIds,
                    enumUnderlyingByName,
                    linkCarrier || symbolDispatch,
                    symbolDispatch,
                    variants,
                    out var abiParameter,
                    out var parameterReason
                )
            )
            {
                reason = parameterReason;
                return false;
            }

            if (
                abiParameter.Kind == AbiKind.StringView
                && IsNonConstLValueReference(parameter.Type)
            )
            {
                // The shim would have to bind a temporary string to a mutable reference.
                reason = "constructors do not accept mutable string references";
                return false;
            }

            if (
                abiParameter.Kind == AbiKind.Opaque
                && abiParameter.IsReference
                && !abiParameter.IsConst
                && !symbolDispatch
                && !CanPassMutableReference(
                    declaration,
                    abiParameter,
                    declarationsByQualifiedName,
                    declarationNames
                )
            )
            {
                // Copy-like constructors that take a mutable reference can instantiate
                // unrelated templates (for example AnyFunction(AnyFunction&)).
                reason = "constructors with mutable reference parameters are not projected";
                return false;
            }

            parameters.Add(abiParameter);
        }

        ApplySignatureQualifiers(parameters, constructor.Signature.Parameters);
        AssignUniqueParameterNames(parameters);

        if (ownsBorrowedString)
        {
            var stringParameters = parameters
                .Select(
                    (parameter, index) =>
                        (Parameter: parameter, Type: constructor.Signature.Parameters[index].Type)
                )
                .Where(pair => pair.Parameter.Kind == AbiKind.StringView)
                .ToList();
            if (stringParameters.Count == 0)
            {
                reason =
                    "the class stores borrowed strings but the constructor has no string parameter";
                return false;
            }

            foreach (var pair in stringParameters)
            {
                if (!IsSafeBorrowedStringParameter(pair.Type))
                {
                    reason =
                        "the class stores borrowed strings and the constructor takes a string by value";
                    return false;
                }
            }
        }

        function = new AbiFunction
        {
            CppName = "hs_create_" + CSharpNaming.ShortHash(constructor.Id),
            Kind = AbiFunctionKind.Create,
            Surface = declaration.Surface,
            DeclarationId = declaration.Id,
            MemberId = constructor.Id,
            ClassCppName = declaration.QualifiedName,
            ClassName = declarationNames[declaration.Id],
            NativeMemberName = constructor.Name,
            CSharpMemberName = "Create",
            ReturnKind = AbiKind.Opaque,
            NativeReturnType = "void*",
            Parameters = parameters,
            CreateViaBorrowedHolder = ownsBorrowedString && !symbolDispatch,
            BorrowedStrings = ownsBorrowedString,
            InlineBody = symbolDispatch && IsInlineBodyConstructor(declaration, constructor),
        };
        return true;
    }

    private static bool IsSafeBorrowedStringParameter(string type)
    {
        var text = type.Trim();
        if (IsStringViewType(text))
        {
            return true;
        }

        if (IsPointerType(text) && text.Contains("char", StringComparison.Ordinal))
        {
            return true;
        }

        if (!IsReferenceType(text) || !IsConstType(text) || IsRValueReference(text))
        {
            return false;
        }

        var stripped = text;
        if (stripped.StartsWith("const ", StringComparison.Ordinal))
        {
            stripped = stripped["const ".Length..].TrimStart();
        }

        while (stripped.EndsWith("&", StringComparison.Ordinal))
        {
            stripped = stripped[..^1].TrimEnd();
        }

        return IsStringType(stripped);
    }

    private static bool CanPassMutableReference(
        DeclarationRecord declaration,
        AbiParameter parameter,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames
    )
    {
        if (declaration.Template is not null)
        {
            // A template constructor can bind a mutable reference to an unrelated implicit
            // specialization; keep those out of the projection.
            return false;
        }

        if (parameter.NativePointee is not { Length: > 0 } pointee)
        {
            return false;
        }

        if (!declarationsByQualifiedName.TryGetValue(pointee, out var pointeeDeclaration))
        {
            // The scanned headers only forward-declare the pointee (the game's Actor or
            // Player, for example). Binding a reference to it needs no definition, and the
            // constructor itself is already declared by a header the shim includes.
            return true;
        }

        return pointeeDeclaration.Access == "public"
            && declarationNames.ContainsKey(pointeeDeclaration.Id);
    }

    private static AbiFunction BuildDestroy(
        DeclarationRecord declaration,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        bool borrowed
    ) =>
        new()
        {
            CppName = "hs_destroy_" + CSharpNaming.ShortHash(declaration.Id),
            Kind = AbiFunctionKind.Destroy,
            Surface = declaration.Surface,
            DeclarationId = declaration.Id,
            ClassCppName = declaration.QualifiedName,
            ClassName = declarationNames[declaration.Id],
            ReturnKind = AbiKind.Void,
            NativeReturnType = "void",
            DestroyViaBorrowedHolder = borrowed,
            BorrowedStrings = borrowed,
        };

    private static bool TryBuildMethod(
        DeclarationRecord declaration,
        MemberRecord method,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlySet<string> destroyableDeclarationIds,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        bool linkCarrier,
        bool symbolDispatch,
        IReadOnlySet<string> symbolDestroyableDeclarationIds,
        IReadOnlyDictionary<string, DeclarationRecord> symbolByValueReturns,
        IReadOnlyDictionary<string, bool> symbolByValueCopyRequired,
        IReadOnlyDictionary<string, DeclarationRecord> symbolVectorElements,
        IReadOnlyDictionary<string, DeclarationRecord> symbolOptionalRecords,
        VariantRegistry variants,
        CallableRegistry callables,
        IReadOnlyDictionary<string, List<MemberRecord>> membersByDeclaration,
        out AbiFunction function,
        out string? reason
    )
    {
        function = null!;
        reason = null;
        // IntrusiveListOperations<Hook, Traits> calls the hook's own accessors; the carrier's
        // list_standard_operations passes the node type for both, and a node that declares
        // none of them makes every instantiated body ill-formed.
        if (
            declaration.Template is not null
            && declaration.QualifiedName.Contains(
                "IntrusiveListOperations<",
                StringComparison.Ordinal
            )
            && declaration.Template.Arguments.Count == 2
            && string.Equals(
                NormalizeTypeName(declaration.Template.Arguments[0].Value),
                NormalizeTypeName(declaration.Template.Arguments[1].Value),
                StringComparison.Ordinal
            )
        )
        {
            reason = "the operations class is instantiated with itself as the hook traits";
            return false;
        }

        if (method.Signature is null)
        {
            reason = "the method signature is unavailable";
            return false;
        }

        if (method.Signature.Variadic)
        {
            reason = "variadic methods are not supported";
            return false;
        }

        if (method.Consteval)
        {
            reason = "consteval methods cannot be called at runtime";
            return false;
        }

        // The copy-assignability fact records that <c>operator=</c> is declared, not that its
        // body compiles; a class whose inline body fails is refused by name instead.
        if (
            method.Name == "operator="
            && !IsMoveAssignment(method)
            && BrokenOwnCopyAssignments.Contains(LeafName(declaration.QualifiedName))
        )
        {
            reason = "the class's own copy assignment body does not compile";
            return false;
        }

        var returnKind = AbiKind.Void;
        var nativeReturnType = method.Signature.ReturnType.Trim();
        string? returnWrapperType = null;
        var returnOwned = false;
        var returnUniquePtr = false;
        var returnOptional = false;
        var returnOptionalPointer = HasTopLevelPointer(method.Signature.ReturnType);
        var returnArray = false;
        var returnSpan = false;
        var arrayElementKind = AbiKind.Void;
        string? arrayElementType = null;
        var arrayElementSharedWrapper = SharedWrapperKind.None;
        var arrayElementOwnership = ArrayElementOwnership.None;
        string? arrayElementWrapperType = null;
        string? arrayElementNativeType = null;
        var sharedWrapper = SharedWrapperKind.None;
        var returnGameRefOut = false;
        string? returnGameRefTypeOut = null;
        var timeConversion = TimeConversion.None;
        string? timeClockType = null;
        string? timeDurationType = null;
        var specialValue = SpecialValueKind.None;
        string? specialValueType = null;
        var mapKeyKind = AbiKind.Void;
        var mapValueKind = AbiKind.Void;
        string? mapValueWrapperType = null;
        var mapValueOwnership = ArrayElementOwnership.None;
        string? mapValueNativeType = null;
        var returnNullable = false;
        var returnExpected = false;
        string? expectedErrorType = null;
        VariantAbiInfo? returnVariant = null;
        CallableAbiInfo? returnCallable = null;
        DeclarationRecord? byValueReturn = null;
        var returnRequiresCopy = false;
        var returnTriviallyCopyable = false;
        var returnOptionalRecord = false;
        var returnOptionalRecordNeedsCopy = false;

        var byValueReturnName = IsPointerOrReferenceType(nativeReturnType)
            ? nativeReturnType
            : NormalizeTypeName(nativeReturnType);
        if (
            symbolDispatch
            && method.Kind is "method" or "operator"
            && IsByValueRecordType(byValueReturnName)
            && symbolByValueReturns.TryGetValue(byValueReturnName, out var byValueDeclaration)
        )
        {
            byValueReturn = byValueDeclaration;
            returnRequiresCopy =
                symbolByValueCopyRequired.TryGetValue(byValueReturnName, out var requiresCopy)
                && requiresCopy;
            returnTriviallyCopyable = byValueDeclaration.TriviallyCopyable;
            returnKind = AbiKind.Opaque;
            returnOwned = true;
            returnWrapperType =
                "global::"
                + declarationNames[byValueDeclaration.Id].NamespaceName
                + "."
                + declarationNames[byValueDeclaration.Id].ClassName;
        }
        else if (
            symbolDispatch
            && TryParseOptional(nativeReturnType, out var optionalReturnInner)
            && TryResolveSymbolOptionalRecord(
                optionalReturnInner,
                symbolOptionalRecords,
                declarationNames,
                out var optionalReturnRecord,
                out var optionalReturnWrapper
            )
        )
        {
            byValueReturn = optionalReturnRecord;
            returnKind = AbiKind.Opaque;
            returnOwned = true;
            returnOptional = true;
            returnNullable = true;
            returnTriviallyCopyable = true;
            returnOptionalRecord = true;
            returnWrapperType = optionalReturnWrapper;
            nativeReturnType = optionalReturnInner;
        }
        else if (
            symbolDispatch
            && TryParseOptional(nativeReturnType, out var optionalCopyInner)
            && TryResolveSymbolOptionalCopyRecord(
                optionalCopyInner,
                symbolByValueReturns,
                declarationNames,
                out var optionalCopyRecord,
                out var optionalCopyWrapper
            )
        )
        {
            // A non-trivially copyable payload is copied out with its copy constructor and
            // the in-place original is destroyed with its destructor.
            byValueReturn = optionalCopyRecord;
            returnKind = AbiKind.Opaque;
            returnOwned = true;
            returnOptional = true;
            returnNullable = true;
            returnTriviallyCopyable = false;
            returnOptionalRecord = true;
            returnOptionalRecordNeedsCopy = true;
            returnWrapperType = optionalCopyWrapper;
            nativeReturnType = optionalCopyInner;
        }
        else if (
            !TryMapReturnType(
                declaration.Surface,
                method.Signature.ReturnType,
                declarationsByQualifiedName,
                declarationNames,
                destroyableDeclarationIds,
                enumUnderlyingByName,
                linkCarrier,
                symbolDispatch,
                symbolDestroyableDeclarationIds,
                symbolDispatch ? symbolVectorElements : null,
                variants,
                callables,
                out returnKind,
                out nativeReturnType,
                out returnWrapperType,
                out returnOwned,
                out returnUniquePtr,
                out returnOptional,
                out returnArray,
                out returnSpan,
                out arrayElementKind,
                out arrayElementType,
                out arrayElementSharedWrapper,
                out arrayElementOwnership,
                out arrayElementWrapperType,
                out arrayElementNativeType,
                out sharedWrapper,
                out timeConversion,
                out timeClockType,
                out timeDurationType,
                out specialValue,
                out specialValueType,
                out mapKeyKind,
                out mapValueKind,
                out mapValueWrapperType,
                out mapValueOwnership,
                out mapValueNativeType,
                out returnNullable,
                out returnExpected,
                out expectedErrorType,
                out returnVariant,
                out returnCallable,
                out returnGameRefOut,
                out returnGameRefTypeOut,
                out var returnReason
            )
        )
        {
            reason = returnReason;
            return false;
        }

        var gameRefReturn = returnGameRefOut;
        var gameRefReturnType = returnGameRefTypeOut;

        var parameters = new List<AbiParameter>();
        foreach (var parameter in method.Signature.Parameters)
        {
            if (
                !TryMapParameter(
                    declaration.Surface,
                    parameter.Name,
                    parameter.Type,
                    declarationsByQualifiedName,
                    declarationNames,
                    destroyableDeclarationIds,
                    enumUnderlyingByName,
                    linkCarrier || symbolDispatch,
                    symbolDispatch,
                    variants,
                    out var abiParameter,
                    out var parameterReason
                )
            )
            {
                reason = parameterReason;
                return false;
            }

            parameters.Add(abiParameter);
        }

        ApplySignatureQualifiers(parameters, method.Signature.Parameters);
        AssignUniqueParameterNames(parameters);

        // A mutable std::string argument is rewritten by the callee. A void method can
        // return the text in place of its result; any other return keeps its own value,
        // so the text travels through a trailing out view instead.
        var mutableStringOut = false;
        var mutableStringOutRef = false;
        var mutableStrings = parameters.Where(parameter => parameter.IsMutableString).ToList();
        if (mutableStrings.Count > 0)
        {
            if (!symbolDispatch)
            {
                reason = "mutable string references require symbol dispatch";
                return false;
            }

            if (mutableStrings.Count > 1)
            {
                reason = "multiple mutable string references are not supported";
                return false;
            }

            if (returnKind == AbiKind.Void)
            {
                returnKind = AbiKind.StringView;
                nativeReturnType = "std::basic_string<char>";
                mutableStringOut = true;
            }
            else
            {
                mutableStringOutRef = true;
            }
        }

        function = new AbiFunction
        {
            CppName = "hs_method_" + CSharpNaming.ShortHash(method.Id),
            Kind = AbiFunctionKind.Method,
            Surface = declaration.Surface,
            DeclarationId = declaration.Id,
            MemberId = method.Id,
            ClassCppName = declaration.QualifiedName,
            ClassName = declarationNames[declaration.Id],
            NativeMemberName = method.Name,
            CSharpMemberName = TypeNames.Sanitize(method.Name),
            ReturnKind = returnKind,
            NativeReturnType = nativeReturnType,
            ReturnPathBuffer = IsPathBufferType(method.Signature.ReturnType),
            ReturnWrapperType = returnWrapperType,
            ReturnOwned = returnOwned,
            ReturnUniquePtr = returnUniquePtr,
            ReturnOptional = returnOptional,
            ReturnOptionalPointer = returnOptional && returnOptionalPointer,
            ReturnArray = returnArray,
            ReturnSpan = returnSpan,
            ArrayElementKind = arrayElementKind,
            ArrayElementType = arrayElementType,
            ArrayElementSharedWrapper = arrayElementSharedWrapper,
            ArrayElementOwnership = arrayElementOwnership,
            ArrayElementWrapperType = arrayElementWrapperType,
            ArrayElementNativeType = arrayElementNativeType,
            SharedWrapper = sharedWrapper,
            // A game reference over EntityContext stores an optional-based record, not a
            // control block; the shim has to bind the record itself.
            ReturnGameRef = gameRefReturn,
            ReturnGameRefType = gameRefReturnType,
            TimeConversion = timeConversion,
            TimeClockType = timeClockType,
            TimeDurationType = timeDurationType,
            SpecialValue = specialValue,
            SpecialValueType = specialValueType,
            MapKeyKind = mapKeyKind,
            MapValueKind = mapValueKind,
            MapValueWrapperType = mapValueWrapperType,
            MapValueOwnership = mapValueOwnership,
            MapValueNativeType = mapValueNativeType,
            ReturnNullable = returnNullable,
            ReturnDeclarationId = byValueReturn?.Id,
            ReturnRequiresCopy = returnRequiresCopy,
            ReturnTriviallyCopyable = returnTriviallyCopyable,
            ReturnOptionalRecord = returnOptionalRecord,
            ReturnOptionalRecordNeedsCopy = returnOptionalRecordNeedsCopy,
            ReturnExpected = returnExpected,
            ExpectedErrorType = expectedErrorType,
            MutableStringOut = mutableStringOut,
            MutableStringOutRef = mutableStringOutRef,
            VariantInfo = returnVariant,
            CallableInfo = returnCallable,
            Parameters = parameters,
            Static = method.Static,
            SelfConst = method.Signature.Const,
            RvalueQualified = method.RefQualifier == "rvalue",
            // Only a template instance needs the inline route: a non-template inline member is
            // usually exported too, and its header can reach game headers that do not compile
            // on their own (MolangScriptArg's implicit copy assignment is deleted under C++20).
            InlineBody =
                symbolDispatch
                && declaration.Template is not null
                && method.Inline
                && (method.Defined || IsPatternCallable(method))
                && !HasAlgorithmRequiringCopy(
                    method,
                    declaration,
                    membersByDeclaration,
                    declarationsByQualifiedName
                ),
        };
        // A pattern-defined copy assignment assigns the payload in place, so it only compiles
        // where the payload is itself assignable. The IR does not record assignability, so the
        // shim guards the call at compile time instead.
        if (
            linkCarrier
            && declaration.Template is not null
            && !method.Defined
            && method.PatternDefined
            && method.Name == "operator="
            && !IsMoveAssignment(method)
        )
        {
            function.TemplateCopyConstruction = true;
            function.TemplateCopyPayload = LastTemplateArgument(function.ClassCppName);
        }
        return true;
    }

    /// <summary>
    /// A member returning <c>std::string&amp;</c> exposes the string by value, so a caller
    /// cannot write through it. A companion setter assigns through the same accessor
    /// (<c>self-&gt;message() = value</c>), which is what a chat rewrite needs.
    /// </summary>
    private static bool TryBuildStringReferenceSetter(
        DeclarationRecord declaration,
        MemberRecord method,
        AbiFunction getter,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlyList<MemberRecord> declarationMembers,
        out AbiFunction setter
    )
    {
        setter = null!;
        if (
            getter.Kind != AbiFunctionKind.Method
            || getter.ReturnKind != AbiKind.StringView
            || getter.ReturnOptional
            || getter.Parameters.Count != 0
            || getter.InlineBody
            // A static member yields the same string to every caller; there is nothing to
            // assign through the accessor.
            || getter.Static
            || !declarationNames.ContainsKey(declaration.Id)
        )
        {
            return false;
        }

        var returnType = method.Signature?.ReturnType;
        if (
            returnType is null
            || !returnType.TrimEnd().EndsWith("&", StringComparison.Ordinal)
            || returnType.TrimEnd().EndsWith("&&", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var referenced = returnType.TrimEnd()[..^1].Trim();
        // A const reference is read-only, so an assignment could not compile.
        if (!IsStringType(referenced) || IsConstType(referenced))
        {
            return false;
        }

        var name = TypeNames.Sanitize(method.Name);
        if (name.StartsWith('@'))
        {
            name = name[1..];
        }

        // The setter reads as the property-style companion of the getter, so `set` is the
        // name it wants. A class that already declares a member with that name keeps its
        // own member and gets `assign` instead.
        var setName = "set" + char.ToUpperInvariant(name[0]) + name[1..];
        if (
            declarationMembers.Any(member =>
                !string.Equals(member.Id, method.Id, StringComparison.Ordinal)
                && string.Equals(member.Name, setName, StringComparison.Ordinal)
            )
        )
        {
            setName = "assign" + char.ToUpperInvariant(name[0]) + name[1..];
        }

        setter = new AbiFunction
        {
            CppName = "hs_set_ref_" + CSharpNaming.ShortHash(method.Id),
            Kind = AbiFunctionKind.StringSetter,
            Surface = declaration.Surface,
            DeclarationId = declaration.Id,
            MemberId = method.Id,
            ClassCppName = declaration.QualifiedName,
            ClassName = declarationNames[declaration.Id],
            NativeMemberName = method.Name,
            CSharpMemberName = setName,
            ReturnKind = AbiKind.Void,
            NativeReturnType = "void",
            Static = method.Static,
            SelfConst = method.Signature?.Const ?? false,
            AccessorIsCall = true,
            Parameters =
            [
                new AbiParameter
                {
                    Name = "value",
                    Kind = AbiKind.StringView,
                    NativeType = "std::basic_string<char> const&",
                },
            ],
        };
        return true;
    }

    private static bool TryMapReturnType(
        string surface,
        string canonical,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlySet<string> destroyableDeclarationIds,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        bool linkCarrier,
        bool symbolDispatch,
        IReadOnlySet<string> symbolDestroyableDeclarationIds,
        IReadOnlyDictionary<string, DeclarationRecord>? symbolVectorElements,
        VariantRegistry variants,
        CallableRegistry callables,
        out AbiKind kind,
        out string nativeType,
        out string? wrapperType,
        out bool owned,
        out bool uniquePtr,
        out bool optional,
        out bool array,
        out bool returnSpan,
        out AbiKind arrayElementKind,
        out string? arrayElementType,
        out SharedWrapperKind arrayElementSharedWrapper,
        out ArrayElementOwnership arrayElementOwnership,
        out string? arrayElementWrapperType,
        out string? arrayElementNativeType,
        out SharedWrapperKind sharedWrapper,
        out TimeConversion timeConversion,
        out string? timeClockType,
        out string? timeDurationType,
        out SpecialValueKind specialValue,
        out string? specialValueType,
        out AbiKind mapKeyKind,
        out AbiKind mapValueKind,
        out string? mapValueWrapperType,
        out ArrayElementOwnership mapValueOwnership,
        out string? mapValueNativeType,
        out bool nullable,
        out bool returnExpected,
        out string? expectedErrorType,
        out VariantAbiInfo? returnVariant,
        out CallableAbiInfo? returnCallable,
        out bool gameRef,
        out string? gameRefType,
        out string? reason
    )
    {
        kind = AbiKind.Void;
        nativeType = canonical.Trim();
        wrapperType = null;
        owned = false;
        uniquePtr = false;
        optional = false;
        array = false;
        returnSpan = false;
        arrayElementKind = AbiKind.Void;
        arrayElementType = null;
        arrayElementSharedWrapper = SharedWrapperKind.None;
        arrayElementOwnership = ArrayElementOwnership.None;
        arrayElementWrapperType = null;
        arrayElementNativeType = null;
        sharedWrapper = SharedWrapperKind.None;
        gameRef = false;
        gameRefType = null;
        timeConversion = TimeConversion.None;
        timeClockType = null;
        timeDurationType = null;
        specialValue = SpecialValueKind.None;
        specialValueType = null;
        mapKeyKind = AbiKind.Void;
        mapValueKind = AbiKind.Void;
        mapValueWrapperType = null;
        mapValueOwnership = ArrayElementOwnership.None;
        mapValueNativeType = null;
        nullable = false;
        returnExpected = false;
        expectedErrorType = null;
        returnVariant = null;
        returnCallable = null;
        reason = null;
        if (nativeType.Length == 0)
        {
            reason = "the return type is empty";
            return false;
        }

        if (TryParseExpected(nativeType, out var expectedValueType, out var expectedError))
        {
            if (
                !IsStringType(expectedError)
                && !string.Equals(expectedError, "ll::Error", StringComparison.Ordinal)
            )
            {
                reason = $"expected error type '{expectedError}' is not supported";
                return false;
            }

            expectedErrorType = expectedError;
            returnExpected = true;
            if (string.Equals(expectedValueType, "void", StringComparison.Ordinal))
            {
                nativeType = "void";
                return true;
            }

            if (
                TryParseOptional(expectedValueType, out _)
                || TryParseOptionalRef(expectedValueType, out _)
            )
            {
                reason = $"expected value type '{expectedValueType}' is not supported";
                return false;
            }

            if (
                !TryMapReturnType(
                    surface,
                    expectedValueType,
                    declarationsByQualifiedName,
                    declarationNames,
                    destroyableDeclarationIds,
                    enumUnderlyingByName,
                    linkCarrier,
                    symbolDispatch,
                    symbolDestroyableDeclarationIds,
                    symbolVectorElements,
                    variants,
                    callables,
                    out kind,
                    out nativeType,
                    out wrapperType,
                    out owned,
                    out uniquePtr,
                    out optional,
                    out array,
                    out returnSpan,
                    out arrayElementKind,
                    out arrayElementType,
                    out arrayElementSharedWrapper,
                    out arrayElementOwnership,
                    out arrayElementWrapperType,
                    out arrayElementNativeType,
                    out sharedWrapper,
                    out timeConversion,
                    out timeClockType,
                    out timeDurationType,
                    out specialValue,
                    out specialValueType,
                    out mapKeyKind,
                    out mapValueKind,
                    out mapValueWrapperType,
                    out mapValueOwnership,
                    out mapValueNativeType,
                    out nullable,
                    out var nestedExpected,
                    out _,
                    out var nestedVariant,
                    out var nestedCallable,
                    out gameRef,
                    out gameRefType,
                    out var expectedValueReason
                )
            )
            {
                reason = $"expected value type '{expectedValueType}': {expectedValueReason}";
                return false;
            }

            if (nestedExpected)
            {
                reason = $"expected value type '{expectedValueType}' is not supported";
                return false;
            }

            returnVariant = nestedVariant;
            returnCallable = nestedCallable;
            return true;
        }

        if (IsStringViewType(nativeType) || IsStringType(nativeType))
        {
            kind = AbiKind.StringView;
            return true;
        }

        if (TryMapEnumUnderlying(nativeType, enumUnderlyingByName, out kind))
        {
            return true;
        }

        if (TryMapFundamental(nativeType, out kind))
        {
            return true;
        }

        var mapType = NormalizeTypeName(nativeType);
        if (
            !IsPointerType(nativeType)
            && TryParseUnorderedMap(mapType, out var mapKey, out var mapValue)
        )
        {
            if (
                !TryMapMapEntryKinds(
                    surface,
                    mapKey,
                    mapValue,
                    declarationsByQualifiedName,
                    declarationNames,
                    destroyableDeclarationIds,
                    enumUnderlyingByName,
                    variants,
                    out var keyKind,
                    out var valueKind,
                    out var valueWrapper,
                    out var valueOwnership,
                    out var valueNative,
                    out var mapVariant,
                    out var mapReason
                )
            )
            {
                if (IsPointerOrReferenceType(nativeType))
                {
                    // Keep reference and pointer maps whose entries cannot be projected as
                    // borrowed handles instead of dropping the member entirely.
                    kind = AbiKind.Opaque;
                    return true;
                }

                reason = mapReason;
                return false;
            }

            kind = AbiKind.MapView;
            mapKeyKind = keyKind;
            mapValueKind = valueKind;
            mapValueWrapperType = valueWrapper;
            mapValueOwnership = valueOwnership;
            mapValueNativeType = valueNative;
            returnVariant = mapVariant;
            return true;
        }

        var callableType = NormalizeTypeName(nativeType);
        if (
            !IsPointerType(nativeType)
            && callables.TryGet(surface, callableType, out var callableInfo)
        )
        {
            kind = AbiKind.Opaque;
            nativeType = callableInfo.NativeType;
            wrapperType = callableInfo.WrapperType;
            owned = true;
            returnCallable = callableInfo;
            return true;
        }

        if (
            !IsPointerType(nativeType)
            && TryParseTimePoint(nativeType, out var timeClock, out var isSystemClock)
        )
        {
            kind = AbiKind.I64;
            timeConversion = isSystemClock
                ? TimeConversion.SystemTimePoint
                : TimeConversion.ClockTimePoint;
            timeClockType = timeClock;
            return true;
        }

        if (!IsPointerType(nativeType) && TryParseDuration(nativeType, out var timeDuration))
        {
            kind = AbiKind.I64;
            timeConversion = TimeConversion.Duration;
            timeDurationType = timeDuration;
            return true;
        }

        if (!IsPointerType(nativeType) && TryParseTypeId(nativeType, out var typeIdCategory))
        {
            kind = AbiKind.U16;
            specialValue = SpecialValueKind.TypeId;
            specialValueType = typeIdCategory;
            return true;
        }

        if (!IsPointerType(nativeType) && IsStrongOrdering(nativeType))
        {
            kind = AbiKind.I8;
            specialValue = SpecialValueKind.StrongOrdering;
            return true;
        }

        if (!IsPointerType(nativeType) && IsFilesystemPath(nativeType))
        {
            kind = AbiKind.StringView;
            specialValue = SpecialValueKind.Path;
            return true;
        }

        var variantType = NormalizeTypeName(nativeType);
        if (
            !IsPointerType(nativeType) && variants.TryGet(surface, variantType, out var variantInfo)
        )
        {
            kind = AbiKind.Opaque;
            nativeType = variantType;
            wrapperType = variantInfo.WrapperType;
            owned = true;
            returnVariant = variantInfo;
            return true;
        }

        if (
            !symbolDispatch
            && TryParseOptionalReference(nativeType, out var optionalReferenceType)
        )
        {
            // A std::optional<T> reference return is copied out through the optional result
            // path; the callee keeps ownership of the referenced optional.
            nativeType = optionalReferenceType;
        }

        // A const std::vector<string/string_view>& return is copied out as an array view
        // instead of being handed over as a borrowed opaque pointer; the callee keeps
        // ownership of the referenced vector.
        if (!IsPointerType(nativeType) && IsReferenceType(nativeType))
        {
            var isStringVector = TryParseVector(
                nativeType,
                out var stringVectorElement,
                out _
            );
            if (
                isStringVector
                && (
                    IsStringViewType(stringVectorElement)
                    || IsStringType(stringVectorElement)
                )
            )
            {
                kind = AbiKind.ArrayView;
                arrayElementKind = AbiKind.StringView;
                arrayElementType = stringVectorElement;
                array = true;
                return true;
            }
        }

        if (IsPointerOrReferenceType(nativeType))
        {
            kind = AbiKind.Opaque;

            // A single-level pointer or lvalue reference to a public declaration becomes a
            // typed borrowed wrapper. The native side keeps ownership; the wrapper only aliases it.
            var pointerText = StripTopLevelQualifiers(nativeType);
            var isPointer = pointerText.EndsWith("*", StringComparison.Ordinal);
            var isLValueReference =
                pointerText.EndsWith("&", StringComparison.Ordinal)
                && !pointerText.EndsWith("&&", StringComparison.Ordinal);
            if (isPointer || isLValueReference)
            {
                var borrowedPointee = StripTopLevelQualifiers(pointerText[..^1].TrimEnd());
                if (
                    !borrowedPointee.EndsWith("*", StringComparison.Ordinal)
                    && !borrowedPointee.EndsWith("&", StringComparison.Ordinal)
                    && declarationsByQualifiedName.TryGetValue(
                        borrowedPointee,
                        out var borrowedDeclaration
                    )
                    && declarationNames.TryGetValue(borrowedDeclaration.Id, out var borrowedName)
                )
                {
                    wrapperType =
                        "global::" + borrowedName.NamespaceName + "." + borrowedName.ClassName;
                    nullable = isPointer;
                }
            }

            return true;
        }

        var isVector = TryParseVector(
            nativeType,
            out var sequenceElement,
            out var sequenceSpelling
        );
        var isSet = !isVector && TryParseUnorderedSet(nativeType, out sequenceElement);
        if (isVector || isSet)
        {
            if (isVector && string.Equals(sequenceElement, "bool", StringComparison.Ordinal))
            {
                // std::vector<bool> is bit-packed: it has no contiguous elements to point at.
                reason = "std::vector<bool> is bit-packed and cannot be read as an array";
                return false;
            }

            if (IsStringViewType(sequenceElement) || IsStringType(sequenceElement))
            {
                kind = AbiKind.ArrayView;
                arrayElementKind = AbiKind.StringView;
                arrayElementType = sequenceElement;
                array = true;
                return true;
            }

            if (
                TryMapEnumUnderlying(sequenceElement, enumUnderlyingByName, out var elementKind)
                || TryMapFundamental(sequenceElement, out elementKind)
            )
            {
                kind = AbiKind.ArrayView;
                arrayElementKind = elementKind;
                arrayElementType = sequenceElement;
                array = true;
                return true;
            }

            if (IsPointerType(sequenceElement))
            {
                kind = AbiKind.ArrayView;
                arrayElementKind = AbiKind.Opaque;
                // The shim rebuilds the vector from the caller's pointer slots; keep the
                // pointee's const so the rebuilt vector converts to the parameter type.
                arrayElementType = isVector ? sequenceSpelling : sequenceElement;
                array = true;
                return true;
            }

            if (TryParseSharedPtr(sequenceElement, out var sharedElement))
            {
                kind = AbiKind.ArrayView;
                arrayElementKind = AbiKind.Shared;
                arrayElementType = sharedElement;
                arrayElementSharedWrapper = SharedWrapperKind.SharedPtr;
                arrayElementNativeType = sharedElement;
                array = true;
                return true;
            }

            if (
                TryParseSharedWrapper(
                    sequenceElement,
                    out var sharedElementWrapper,
                    out var wrappedElement
                )
            )
            {
                kind = AbiKind.ArrayView;
                arrayElementKind = AbiKind.Shared;
                arrayElementType = wrappedElement;
                arrayElementSharedWrapper = sharedElementWrapper;
                arrayElementNativeType = wrappedElement;
                array = true;
                return true;
            }

            if (
                variants.TryGet(
                    surface,
                    NormalizeTypeName(sequenceElement),
                    out var sequenceVariant
                )
            )
            {
                var sequenceVariantType = NormalizeTypeName(sequenceElement);
                kind = AbiKind.ArrayView;
                arrayElementKind = AbiKind.Opaque;
                arrayElementType = sequenceVariantType;
                arrayElementOwnership = ArrayElementOwnership.VariantCopy;
                arrayElementWrapperType = sequenceVariant.WrapperType;
                arrayElementNativeType = sequenceVariantType;
                returnVariant = sequenceVariant;
                array = true;
                return true;
            }

            if (
                TryParseUniquePtr(sequenceElement, out var uniqueElement)
                && TryResolveRecordWrapper(
                    uniqueElement,
                    declarationsByQualifiedName,
                    declarationNames,
                    destroyableDeclarationIds,
                    true,
                    out var uniqueWrapper
                )
            )
            {
                kind = AbiKind.ArrayView;
                arrayElementKind = AbiKind.Opaque;
                arrayElementType = uniqueElement;
                arrayElementOwnership = ArrayElementOwnership.UniquePtr;
                arrayElementWrapperType = uniqueWrapper;
                arrayElementNativeType = uniqueElement;
                array = true;
                return true;
            }

            if (
                TryParseOptional(sequenceElement, out var optionalElement)
                && TryResolveRecordWrapper(
                    optionalElement,
                    declarationsByQualifiedName,
                    declarationNames,
                    destroyableDeclarationIds,
                    false,
                    out var optionalWrapper
                )
            )
            {
                kind = AbiKind.ArrayView;
                arrayElementKind = AbiKind.Opaque;
                arrayElementType = optionalElement;
                arrayElementOwnership = ArrayElementOwnership.OptionalRecordCopy;
                arrayElementWrapperType = optionalWrapper;
                arrayElementNativeType = optionalElement;
                array = true;
                return true;
            }

            // Symbol dispatch owns record elements through the shim's aligned byte copies, so
            // it does not require a compiled-in destroy function for the element type.
            var recordWrapper =
                TryResolveRecordWrapper(
                    sequenceElement,
                    declarationsByQualifiedName,
                    declarationNames,
                    destroyableDeclarationIds,
                    false,
                    out var resolvedRecordWrapper
                )
                    ? resolvedRecordWrapper
                : symbolVectorElements is not null
                && symbolVectorElements.TryGetValue(sequenceElement, out var symbolVectorElement)
                && declarationNames.TryGetValue(
                    symbolVectorElement.Id,
                    out var symbolVectorElementName
                )
                    ? "global::"
                        + symbolVectorElementName.NamespaceName
                        + "."
                        + symbolVectorElementName.ClassName
                : null;
            if (recordWrapper is not null)
            {
                kind = AbiKind.ArrayView;
                arrayElementKind = AbiKind.Opaque;
                arrayElementType = sequenceElement;
                arrayElementOwnership = ArrayElementOwnership.RecordCopy;
                arrayElementWrapperType = recordWrapper;
                arrayElementNativeType = sequenceElement;
                array = true;
                return true;
            }

            reason =
                $"{(isSet ? "set" : "vector")} return type '{sequenceElement}' is not supported";
            return false;
        }

        if (TryParseOptionalRef(nativeType, out var optionalRefInner))
        {
            kind = AbiKind.Opaque;
            nativeType = optionalRefInner;
            optional = true;
            nullable = true;

            // optional_ref is a borrowed view; use the same typed wrapper path as T*/T&.
            var optionalRefPointee = StripTopLevelQualifiers(optionalRefInner);
            if (
                !optionalRefPointee.EndsWith("*", StringComparison.Ordinal)
                && !optionalRefPointee.EndsWith("&", StringComparison.Ordinal)
                && declarationsByQualifiedName.TryGetValue(
                    optionalRefPointee,
                    out var optionalRefDeclaration
                )
                && declarationNames.TryGetValue(optionalRefDeclaration.Id, out var optionalRefName)
            )
            {
                wrapperType =
                    "global::" + optionalRefName.NamespaceName + "." + optionalRefName.ClassName;
            }

            return true;
        }

        if (TryParseOptional(nativeType, out var optionalInner))
        {
            if (IsStringViewType(optionalInner) || IsStringType(optionalInner))
            {
                kind = AbiKind.StringView;
                nativeType = optionalInner;
                optional = true;
                nullable = true;
                return true;
            }

            if (
                TryMapEnumUnderlying(optionalInner, enumUnderlyingByName, out kind)
                || TryMapFundamental(optionalInner, out kind)
            )
            {
                nativeType = optionalInner;
                optional = true;
                nullable = true;
                return true;
            }

            if (
                TryParseTimePoint(optionalInner, out var optionalClock, out var optionalSystemClock)
            )
            {
                kind = AbiKind.I64;
                nativeType = optionalInner;
                optional = true;
                nullable = true;
                timeConversion = optionalSystemClock
                    ? TimeConversion.SystemTimePoint
                    : TimeConversion.ClockTimePoint;
                timeClockType = optionalClock;
                return true;
            }

            if (TryParseDuration(optionalInner, out var optionalDuration))
            {
                kind = AbiKind.I64;
                nativeType = optionalInner;
                optional = true;
                nullable = true;
                timeConversion = TimeConversion.Duration;
                timeDurationType = optionalDuration;
                return true;
            }

            if (TryParseTypeId(optionalInner, out var optionalTypeId))
            {
                kind = AbiKind.U16;
                nativeType = optionalInner;
                optional = true;
                nullable = true;
                specialValue = SpecialValueKind.TypeId;
                specialValueType = optionalTypeId;
                return true;
            }

            if (IsStrongOrdering(optionalInner))
            {
                kind = AbiKind.I8;
                nativeType = optionalInner;
                optional = true;
                nullable = true;
                specialValue = SpecialValueKind.StrongOrdering;
                return true;
            }

            if (IsFilesystemPath(optionalInner))
            {
                kind = AbiKind.StringView;
                nativeType = optionalInner;
                optional = true;
                nullable = true;
                specialValue = SpecialValueKind.Path;
                return true;
            }

            if (variants.TryGet(surface, NormalizeTypeName(optionalInner), out var optionalVariant))
            {
                kind = AbiKind.Opaque;
                nativeType = NormalizeTypeName(optionalInner);
                wrapperType = optionalVariant.WrapperType;
                owned = true;
                optional = true;
                nullable = true;
                returnVariant = optionalVariant;
                return true;
            }

            if (!linkCarrier || !IsByValueRecordType(optionalInner))
            {
                reason = $"optional return type '{optionalInner}' is not supported";
                return false;
            }

            if (
                !declarationsByQualifiedName.TryGetValue(optionalInner, out var optionalDeclaration)
            )
            {
                reason =
                    $"optional return type '{optionalInner}' is not a known bindable declaration";
                return false;
            }

            if (
                optionalDeclaration.Abstract
                || !destroyableDeclarationIds.Contains(optionalDeclaration.Id)
            )
            {
                reason = $"optional return type '{optionalInner}' has no accessible destructor";
                return false;
            }

            if (!declarationNames.TryGetValue(optionalDeclaration.Id, out var optionalName))
            {
                reason = $"optional return type '{optionalInner}' has no generated wrapper";
                return false;
            }

            kind = AbiKind.Opaque;
            nativeType = optionalInner;
            wrapperType = "global::" + optionalName.NamespaceName + "." + optionalName.ClassName;
            owned = true;
            optional = true;
            nullable = true;
            return true;
        }

        if (TryParseSharedPtr(nativeType, out var sharedPointee))
        {
            // The shim keeps one shared reference alive in a heap holder; the managed
            // wrapper releases it through the returned release callback.
            kind = AbiKind.Shared;
            nativeType = sharedPointee;
            sharedWrapper = SharedWrapperKind.SharedPtr;
            nullable = true;
            return true;
        }

        if (TryParseWeakPtr(nativeType, out var weakPointee))
        {
            // A weak result is locked once and surfaced as a strong snapshot; expired
            // references produce a null handle.
            kind = AbiKind.Shared;
            nativeType = weakPointee;
            sharedWrapper = SharedWrapperKind.WeakPtr;
            nullable = true;
            return true;
        }

        if (
            symbolDispatch
            && TryParseReferenceWrapper(
                nativeType,
                out var referenceWrapper,
                out var referencePointee
            )
        )
        {
            // OwnerPtr and StackRefResult hold a shared_ptr, and WeakRef holds a weak_ptr.
            // Bedrock::NonOwnerPointer holds a shared_ptr to a control block whose first field
            // points at the live object. The symbol shim uses the shared/weak return ABI and
            // resolves the non-owner target from that control block.
            kind = AbiKind.Shared;
            nativeType = referencePointee;
            sharedWrapper = referenceWrapper;
            // The EntityContext specializations store an optional-based record instead of
            // a shared_ptr; the record itself is what the shim has to keep alive.
            gameRef = IsEntityContextGameRef(referencePointee);
            gameRefType = gameRef ? StripTopLevelQualifiers(canonical).Trim() : null;
            nullable = true;
            return true;
        }

        if (TryParseSharedWrapper(nativeType, out var sharedWrapperKind, out var wrappedPointee))
        {
            kind = AbiKind.Shared;
            nativeType = wrappedPointee;
            sharedWrapper = sharedWrapperKind;
            nullable = sharedWrapperKind == SharedWrapperKind.Nullable;
            return true;
        }

        if (TryParsePathBuffer(nativeType, out var pathBufferType))
        {
            // Core::PathBuffer<T> stores exactly one T value with the same layout and the same
            // non-trivial return ABI as T, so the managed side sees a string. The class leaves
            // its members unavailable wherever it is only forward-declared, so the shim reads
            // the storage through a std::string alias instead of calling data()/size().
            kind = AbiKind.StringView;
            nativeType = pathBufferType;
            return true;
        }

        if (TryParseUniquePtr(nativeType, out var uniquePointee))
        {
            if (!declarationsByQualifiedName.TryGetValue(uniquePointee, out var pointeeDeclaration))
            {
                reason =
                    $"unique_ptr return type '{uniquePointee}' is not a known bindable declaration";
                return false;
            }

            if (
                !destroyableDeclarationIds.Contains(pointeeDeclaration.Id)
                && !(
                    symbolDispatch
                    && symbolDestroyableDeclarationIds.Contains(pointeeDeclaration.Id)
                )
            )
            {
                reason = $"unique_ptr return type '{uniquePointee}' has no accessible destructor";
                return false;
            }

            if (!declarationNames.TryGetValue(pointeeDeclaration.Id, out var uniqueName))
            {
                reason = $"unique_ptr return type '{uniquePointee}' has no generated wrapper";
                return false;
            }

            kind = AbiKind.Opaque;
            nativeType = uniquePointee;
            wrapperType = "global::" + uniqueName.NamespaceName + "." + uniqueName.ClassName;
            owned = true;
            uniquePtr = true;
            nullable = true;
            return true;
        }

        if (symbolDispatch && TryParseSpan(nativeType, out var spanElement))
        {
            var spanElementText = spanElement.Trim();
            if (
                spanElementText.StartsWith("gsl::not_null<", StringComparison.Ordinal)
                && spanElementText.EndsWith(">", StringComparison.Ordinal)
            )
            {
                var inner = spanElementText["gsl::not_null<".Length..^1].Trim();
                if (IsPointerType(inner))
                {
                    spanElementText = inner;
                }
            }

            arrayElementOwnership = ArrayElementOwnership.None;
            if (IsPointerType(spanElementText))
            {
                // Pointer elements surface as nint[] without ownership.
                arrayElementKind = AbiKind.Opaque;
                arrayElementNativeType = spanElementText;
            }
            else if (
                TryMapEnumUnderlying(spanElementText, enumUnderlyingByName, out var spanScalar)
                || TryMapFundamental(spanElementText, out spanScalar)
            )
            {
                // Scalars are copied into a managed array right after the call.
                arrayElementKind = spanScalar;
                arrayElementNativeType = spanElementText;
            }
            else if (
                (
                    TryResolveRecordWrapper(
                        spanElementText,
                        declarationsByQualifiedName,
                        declarationNames,
                        destroyableDeclarationIds,
                        false,
                        out var resolvedSpanWrapper
                    )
                        ? resolvedSpanWrapper
                    : symbolVectorElements is not null
                    && symbolVectorElements.TryGetValue(
                        StripTopLevelQualifiers(spanElementText),
                        out var spanElementRecord
                    )
                    && declarationNames.TryGetValue(spanElementRecord.Id, out var spanElementName)
                        ? "global::"
                            + spanElementName.NamespaceName
                            + "."
                            + spanElementName.ClassName
                    : null
                ) is
                { } spanRecordWrapper
            )
            {
                // A borrowed span of records is copied element by element so each wrapper
                // owns its storage.
                arrayElementKind = AbiKind.Opaque;
                arrayElementType = StripTopLevelQualifiers(spanElementText);
                arrayElementOwnership = ArrayElementOwnership.RecordCopy;
                arrayElementWrapperType = spanRecordWrapper;
                arrayElementNativeType = StripTopLevelQualifiers(spanElementText);
            }
            else
            {
                reason = $"span element type '{spanElementText}' is not supported";
                return false;
            }

            // gsl::span<T> is a 16-byte {size, pointer} view. The shim converts it to the
            // pointer-first C ABI view.
            kind = AbiKind.ArrayView;
            nativeType = canonical.Trim();
            array = true;
            returnSpan = true;
            return true;
        }

        if (IsMemberFunctionPointerType(nativeType))
        {
            // A pointer-to-member-function is pointer-sized; the shim bit-casts it to a
            // pointer-sized integer and the managed side carries it as an opaque value.
            kind = AbiKind.ISize;
            nativeType = canonical.Trim();
            return true;
        }

        if (!IsByValueRecordType(nativeType))
        {
            reason = $"return type '{canonical}' is not supported";
            return false;
        }

        if (!linkCarrier)
        {
            reason =
                $"by-value return type '{canonical}' requires --link-carrier or --virtual-dispatch";
            return false;
        }

        // A by-value record result is copied into a shim-owned object. The copy can only be
        // released through the class emitted destroy function, so require an accessible one.
        var byValueName = StripTopLevelQualifiers(nativeType);
        if (!declarationsByQualifiedName.TryGetValue(byValueName, out var resultDeclaration))
        {
            reason = $"by-value return type '{byValueName}' is not a known bindable declaration";
            return false;
        }

        if (resultDeclaration.Abstract)
        {
            reason = $"by-value return type '{byValueName}' is abstract";
            return false;
        }

        if (!destroyableDeclarationIds.Contains(resultDeclaration.Id))
        {
            reason = $"by-value return type '{byValueName}' has no accessible destructor";
            return false;
        }

        if (!declarationNames.TryGetValue(resultDeclaration.Id, out var resultName))
        {
            reason = $"by-value return type '{byValueName}' has no generated wrapper";
            return false;
        }

        kind = AbiKind.Opaque;
        nativeType = byValueName;
        wrapperType = "global::" + resultName.NamespaceName + "." + resultName.ClassName;
        owned = true;
        return true;
    }

    /// <summary>
    /// Recognizes <c>std::vector&lt;T&gt;</c>. <paramref name="element"/> drops the top-level
    /// qualifiers so it can be used as a lookup key; <paramref name="elementSpelling"/> keeps
    /// them, because a pointer element has to be spelled with its pointee's const to convert.
    /// </summary>
    private static bool TryParseVector(
        string canonical,
        out string element,
        out string elementSpelling
    )
    {
        element = "";
        elementSpelling = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::vector<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        // The symbol frontend spells the default allocator explicitly; the header frontend
        // omits it. A custom allocator is a different type and must not be reinterpreted.
        if (
            arguments.Count is not (1 or 2)
            || (
                arguments.Count == 2
                && !arguments[1]
                    .Replace(" ", "", StringComparison.Ordinal)
                    .StartsWith("std::allocator<", StringComparison.Ordinal)
            )
        )
        {
            return false;
        }

        element = StripTopLevelQualifiers(arguments[0].Trim());
        elementSpelling = arguments[0].Trim();
        return element.Length > 0;
    }

    private static bool TryParseVector(string canonical, out string element) =>
        TryParseVector(canonical, out element, out _);

    private static bool TryParseVariant(string canonical, out List<string> alternatives)
    {
        alternatives = [];
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::variant<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        foreach (var argument in SplitTemplateArguments(text[prefix.Length..^1].Trim()))
        {
            var alternative = StripTopLevelQualifiers(argument.Trim());
            if (alternative.Length == 0)
            {
                return false;
            }

            alternatives.Add(alternative);
        }

        return alternatives.Count > 0;
    }

    private static string VariantScalarName(AbiKind kind) =>
        kind switch
        {
            AbiKind.Bool => "Bool",
            AbiKind.I8 => "SByte",
            AbiKind.U8 => "Byte",
            AbiKind.I16 => "Int16",
            AbiKind.U16 => "UInt16",
            AbiKind.I32 => "Int32",
            AbiKind.U32 => "UInt32",
            AbiKind.I64 => "Int64",
            AbiKind.U64 => "UInt64",
            AbiKind.USize => "NUInt",
            AbiKind.ISize => "NInt",
            AbiKind.F32 => "Single",
            AbiKind.F64 => "Double",
            _ => "Value",
        };

    private static string VariantPointerName(string nativeType)
    {
        var text = nativeType.TrimEnd();
        while (text.EndsWith("*", StringComparison.Ordinal))
        {
            text = text[..^1].TrimEnd();
        }

        return TypeNames.Sanitize(TypeNames.NativeName(text)) + "Pointer";
    }

    private static CallableRegistry BuildCallableRegistry(
        IReadOnlyList<IrRecord> records,
        IReadOnlyDictionary<string, string> enumUnderlyingByName
    )
    {
        var surfaceByDeclaration = records
            .OfType<DeclarationRecord>()
            .ToDictionary(
                declaration => declaration.Id,
                declaration => declaration.Surface,
                StringComparer.Ordinal
            );
        var registry = new CallableRegistry();
        foreach (var member in records.OfType<MemberRecord>())
        {
            if (
                member.Signature is null
                || IsPointerOrReferenceType(member.Signature.ReturnType)
                || !surfaceByDeclaration.TryGetValue(member.DeclarationId, out var surface)
            )
            {
                continue;
            }

            var callableType = NormalizeTypeName(member.Signature.ReturnType);
            if (
                !callableType.StartsWith("std::function<", StringComparison.Ordinal)
                || registry.TryGet(surface, callableType, out _)
            )
            {
                continue;
            }

            if (!TryParseStdFunction(callableType, enumUnderlyingByName, out var signature, out _))
            {
                continue;
            }

            registry.Add(
                new CallableAbiInfo
                {
                    NativeType = callableType,
                    Surface = surface,
                    ClassName = "Function_" + CSharpNaming.ShortHash(callableType),
                    Signature = signature,
                }
            );
        }

        return registry;
    }

    private static IEnumerable<AbiFunction> BuildCallableFunctions(CallableAbiInfo info)
    {
        var hash = CSharpNaming.ShortHash(info.NativeType);
        var declarationId = "callable:" + info.NativeType;
        var className = new DeclarationName(info.NamespaceName, "", info.ClassName);
        var parameters = new List<AbiParameter>();
        for (var index = 0; index < info.Signature.Arguments.Count; index++)
        {
            parameters.Add(ToCallableParameter(info.Signature.Arguments[index], index));
        }

        var invoke = new AbiFunction
        {
            CppName = $"hs_callable_{hash}_invoke",
            Kind = AbiFunctionKind.Method,
            Surface = info.Surface,
            DeclarationId = declarationId,
            MemberId = declarationId + ":invoke",
            ClassCppName = info.NativeType,
            ClassName = className,
            NativeMemberName = "operator()",
            CSharpMemberName = "Invoke",
            ReturnKind = info.Signature.ReturnKind,
            NativeReturnType = info.Signature.ReturnNativeType,
            Parameters = parameters,
            CallableInfo = info,
            CallableOp = CallableOp.Invoke,
        };
        var destroy = new AbiFunction
        {
            CppName = $"hs_callable_{hash}_destroy",
            Kind = AbiFunctionKind.Destroy,
            Surface = info.Surface,
            DeclarationId = declarationId,
            MemberId = declarationId + ":destroy",
            ClassCppName = info.NativeType,
            ClassName = className,
            NativeMemberName = "~function",
            CSharpMemberName = "Dispose",
            ReturnKind = AbiKind.Void,
            Parameters = [],
            CallableInfo = info,
        };
        info.InvokeFunction = invoke;
        info.DestroyFunction = destroy;
        return [invoke, destroy];
    }

    private static AbiParameter ToCallableParameter(AbiCallbackArgument argument, int index)
    {
        var name = "arg" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (argument.Kind != AbiKind.Opaque)
        {
            return new AbiParameter
            {
                Name = name,
                Kind = argument.Kind,
                NativeType = argument.NativeType,
            };
        }

        if (
            !argument.IsPointer
            && !argument.IsReference
            && IsByValueRecordType(argument.NativeType)
        )
        {
            var recordType = NormalizeTypeName(argument.NativeType);
            return new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Opaque,
                NativeType = argument.NativeType,
                NativePointee = recordType,
                IsReference = true,
                IsConst = true,
            };
        }

        return new AbiParameter
        {
            Name = name,
            Kind = AbiKind.Opaque,
            NativeType = argument.NativeType,
            NativePointee = ExtractPointee(argument.NativeType),
            IsReference = argument.IsReference,
            IsConst = argument.IsConst,
        };
    }

    private static HashSet<string> CollectMemberlessVariantAlternatives(
        IReadOnlyList<IrRecord> records,
        IReadOnlyDictionary<string, List<MemberRecord>> membersByDeclaration,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName
    )
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in records.OfType<MemberRecord>())
        {
            if (member.Signature is not null)
            {
                Consider(member.Signature.ReturnType);
                foreach (var parameter in member.Signature.Parameters)
                {
                    Consider(parameter.Type);
                }
            }

            if (member.Type is not null)
            {
                Consider(member.Type.Canonical);
            }
        }

        return result;

        void Consider(string type)
        {
            var normalized = NormalizeTypeName(type);
            if (TryParseVariant(normalized, out var alternatives))
            {
                foreach (var alternative in alternatives)
                {
                    if (
                        !declarationsByQualifiedName.TryGetValue(alternative, out var declaration)
                        || declaration.Access != "public"
                        || declaration.Abstract
                        || !declaration.CopyConstructible
                        || membersByDeclaration.ContainsKey(declaration.Id)
                    )
                    {
                        continue;
                    }

                    result.Add(declaration.Id);
                }

                return;
            }

            if (TryParseUnorderedMap(normalized, out var mapKey, out var mapValue))
            {
                Consider(mapKey);
                Consider(mapValue);
                return;
            }

            if (
                TryParseOptional(normalized, out var inner)
                || TryParseOptionalRef(normalized, out inner)
                || TryParseExpected(normalized, out inner, out _)
                || TryParseVector(normalized, out inner)
            )
            {
                Consider(inner);
            }
        }
    }

    private static VariantRegistry BuildVariantRegistry(
        IReadOnlyList<IrRecord> records,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlySet<string> destroyableDeclarationIds,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        bool allowOwnedByValue
    )
    {
        var surfaceByDeclaration = records
            .OfType<DeclarationRecord>()
            .ToDictionary(
                declaration => declaration.Id,
                declaration => declaration.Surface,
                StringComparer.Ordinal
            );
        var registry = new VariantRegistry();
        foreach (var member in records.OfType<MemberRecord>())
        {
            if (!surfaceByDeclaration.TryGetValue(member.DeclarationId, out var surface))
            {
                continue;
            }

            if (member.Signature is not null)
            {
                Consider(surface, member.Signature.ReturnType);
                foreach (var parameter in member.Signature.Parameters)
                {
                    Consider(surface, parameter.Type);
                }
            }

            if (member.Type is not null)
            {
                Consider(surface, member.Type.Canonical);
            }
        }

        return registry;

        void Consider(string surface, string type)
        {
            var normalized = NormalizeTypeName(type);
            if (TryParseVariant(normalized, out _))
            {
                Register(surface, normalized);
                return;
            }

            if (TryParseUnorderedMap(normalized, out var mapKey, out var mapValue))
            {
                Consider(surface, mapKey);
                Consider(surface, mapValue);
                return;
            }

            if (
                TryParseOptional(normalized, out var inner)
                || TryParseOptionalRef(normalized, out inner)
                || TryParseExpected(normalized, out inner, out _)
                || TryParseVector(normalized, out inner)
            )
            {
                Consider(surface, inner);
            }
        }

        void Register(string surface, string nativeType)
        {
            if (
                registry.TryGet(surface, nativeType, out _)
                || !TryParseVariant(nativeType, out var alternativeTypes)
            )
            {
                return;
            }

            var alternatives = new List<VariantAlternative>();
            var usedNames = new HashSet<string>(StringComparer.Ordinal);
            var usedTypes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var alternativeType in alternativeTypes)
            {
                if (!usedTypes.Add(alternativeType))
                {
                    return;
                }

                VariantAlternativeKind kind;
                AbiKind scalarKind = AbiKind.Void;
                string? wrapperType = null;
                string baseName;
                if (IsStringType(alternativeType))
                {
                    kind = VariantAlternativeKind.String;
                    baseName = "String";
                }
                else if (
                    TryMapEnumUnderlying(alternativeType, enumUnderlyingByName, out scalarKind)
                    || TryMapFundamental(alternativeType, out scalarKind)
                )
                {
                    kind = VariantAlternativeKind.Scalar;
                    baseName = VariantScalarName(scalarKind);
                }
                else if (
                    IsPointerType(alternativeType)
                    && !alternativeType.Contains('(', StringComparison.Ordinal)
                )
                {
                    kind = VariantAlternativeKind.Pointer;
                    baseName = VariantPointerName(alternativeType);
                }
                else if (
                    allowOwnedByValue
                    && declarationsByQualifiedName.TryGetValue(alternativeType, out var declaration)
                    && declaration.Access == "public"
                    && !declaration.Abstract
                    && declaration.CopyConstructible
                    && destroyableDeclarationIds.Contains(declaration.Id)
                    && declarationNames.TryGetValue(declaration.Id, out var alternativeName)
                )
                {
                    kind = VariantAlternativeKind.Record;
                    wrapperType =
                        "global::"
                        + alternativeName.NamespaceName
                        + "."
                        + alternativeName.ClassName;
                    baseName = TypeNames.Sanitize(TypeNames.NativeName(alternativeType));
                }
                else
                {
                    return;
                }

                var managedName = baseName;
                var suffix = 2;
                while (!usedNames.Add(managedName))
                {
                    managedName = baseName + "_" + suffix;
                    suffix++;
                }

                alternatives.Add(
                    new VariantAlternative
                    {
                        Index = alternatives.Count,
                        NativeType = alternativeType,
                        Kind = kind,
                        ScalarKind = scalarKind,
                        WrapperType = wrapperType,
                        ManagedName = managedName,
                    }
                );
            }

            registry.Add(
                new VariantAbiInfo
                {
                    NativeType = nativeType,
                    Surface = surface,
                    ClassName = "Variant_" + CSharpNaming.ShortHash(nativeType),
                    Alternatives = alternatives,
                }
            );
        }
    }

    private static IEnumerable<AbiFunction> BuildVariantFunctions(VariantAbiInfo info)
    {
        var functions = new List<AbiFunction>();
        var hash = CSharpNaming.ShortHash(info.NativeType);
        var className = new DeclarationName(info.NamespaceName, "", info.ClassName);
        var declarationId = "variant:" + info.NativeType;

        foreach (var alternative in info.Alternatives)
        {
            var parameters = new List<AbiParameter>();
            switch (alternative.Kind)
            {
                case VariantAlternativeKind.String:
                    parameters.Add(
                        new AbiParameter
                        {
                            Name = "value",
                            Kind = AbiKind.StringView,
                            NativeType = alternative.NativeType,
                        }
                    );
                    break;
                case VariantAlternativeKind.Record:
                    parameters.Add(
                        new AbiParameter
                        {
                            Name = "value",
                            Kind = AbiKind.Opaque,
                            NativeType = alternative.NativeType,
                            NativePointee = alternative.NativeType,
                            IsReference = true,
                            IsConst = true,
                            WrapperType = alternative.WrapperType,
                        }
                    );
                    break;
                case VariantAlternativeKind.Pointer:
                    parameters.Add(
                        new AbiParameter
                        {
                            Name = "value",
                            Kind = AbiKind.Opaque,
                            NativeType = alternative.NativeType,
                            NativePointee = alternative.NativeType,
                        }
                    );
                    break;
                case VariantAlternativeKind.Scalar:
                    parameters.Add(
                        new AbiParameter
                        {
                            Name = "value",
                            Kind = alternative.ScalarKind,
                            NativeType = alternative.NativeType,
                        }
                    );
                    break;
            }

            var create = new AbiFunction
            {
                CppName = $"hs_variant_{hash}_create_{alternative.Index}",
                Kind = AbiFunctionKind.Create,
                Surface = info.Surface,
                DeclarationId = declarationId,
                MemberId = $"{declarationId}:create:{alternative.Index}",
                ClassCppName = info.NativeType,
                ClassName = className,
                NativeMemberName = "create",
                CSharpMemberName = "Create" + alternative.ManagedName,
                ReturnKind = AbiKind.Opaque,
                NativeReturnType = info.NativeType,
                Parameters = parameters,
                Static = true,
                VariantInfo = info,
                VariantOp = VariantOp.Create,
                VariantAlternative = alternative,
            };
            info.CreateFunctions.Add(create);
            functions.Add(create);

            var getKind = alternative.Kind switch
            {
                VariantAlternativeKind.String => AbiKind.StringView,
                VariantAlternativeKind.Scalar => alternative.ScalarKind,
                _ => AbiKind.Opaque,
            };
            var get = new AbiFunction
            {
                CppName = $"hs_variant_{hash}_get_{alternative.Index}",
                Kind = AbiFunctionKind.Method,
                Surface = info.Surface,
                DeclarationId = declarationId,
                MemberId = $"{declarationId}:get:{alternative.Index}",
                ClassCppName = info.NativeType,
                ClassName = className,
                NativeMemberName = "get",
                CSharpMemberName = "As" + alternative.ManagedName,
                ReturnKind = getKind,
                NativeReturnType = alternative.NativeType,
                Parameters = [],
                VariantInfo = info,
                VariantOp = VariantOp.Get,
                VariantAlternative = alternative,
            };
            info.GetFunctions.Add(get);
            functions.Add(get);
        }

        var index = new AbiFunction
        {
            CppName = $"hs_variant_{hash}_index",
            Kind = AbiFunctionKind.Method,
            Surface = info.Surface,
            DeclarationId = declarationId,
            MemberId = declarationId + ":index",
            ClassCppName = info.NativeType,
            ClassName = className,
            NativeMemberName = "index",
            CSharpMemberName = "Index",
            ReturnKind = AbiKind.I32,
            NativeReturnType = "int",
            Parameters = [],
            VariantInfo = info,
            VariantOp = VariantOp.Index,
        };
        info.IndexFunction = index;
        functions.Add(index);

        var destroy = new AbiFunction
        {
            CppName = $"hs_variant_{hash}_destroy",
            Kind = AbiFunctionKind.Destroy,
            Surface = info.Surface,
            DeclarationId = declarationId,
            MemberId = declarationId + ":destroy",
            ClassCppName = info.NativeType,
            ClassName = className,
            NativeMemberName = "~variant",
            CSharpMemberName = "Dispose",
            ReturnKind = AbiKind.Void,
            Parameters = [],
            VariantInfo = info,
        };
        info.DestroyFunction = destroy;
        functions.Add(destroy);
        return functions;
    }

    private static bool TryParseExpected(
        string canonical,
        out string valueType,
        out string errorType
    )
    {
        valueType = "";
        errorType = "";
        var text = NormalizeTypeName(canonical);
        var prefix =
            text.StartsWith("nonstd::expected_lite::expected<", StringComparison.Ordinal)
                ? "nonstd::expected_lite::expected<"
            : text.StartsWith("nonstd::expected<", StringComparison.Ordinal) ? "nonstd::expected<"
            : null;
        if (prefix is null || !text.EndsWith(">", StringComparison.Ordinal))
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 2)
        {
            return false;
        }

        valueType = StripTopLevelQualifiers(arguments[0].Trim());
        errorType = StripTopLevelQualifiers(arguments[1].Trim());
        return valueType.Length > 0 && errorType.Length > 0;
    }

    private static bool TryParseOptionalRef(string canonical, out string inner)
    {
        inner = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "optional_ref<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 1)
        {
            return false;
        }

        inner = StripTopLevelQualifiers(arguments[0].Trim());
        return inner.Length > 0;
    }

    private static bool TryParseOptionalReference(string canonical, out string optionalType)
    {
        optionalType = "";
        var text = canonical.Trim();
        if (
            !text.EndsWith("&", StringComparison.Ordinal)
            || text.EndsWith("&&", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var pointee = StripTopLevelQualifiers(text[..^1].TrimEnd());
        if (!TryParseOptional(pointee, out _))
        {
            return false;
        }

        optionalType = pointee;
        return true;
    }

    private static bool TryParseOptional(string canonical, out string inner)
    {
        inner = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::optional<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 1)
        {
            return false;
        }

        inner = StripTopLevelQualifiers(arguments[0].Trim());
        return inner.Length > 0;
    }

    private static bool TryParseTimePoint(
        string canonical,
        out string clockType,
        out bool isSystemClock
    )
    {
        clockType = "";
        isSystemClock = false;
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::chrono::time_point<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count is < 1 or > 2)
        {
            return false;
        }

        clockType = StripTopLevelQualifiers(arguments[0].Trim());
        isSystemClock = string.Equals(
            clockType,
            "std::chrono::system_clock",
            StringComparison.Ordinal
        );
        return clockType.Length > 0;
    }

    private static bool TryParseDuration(string canonical, out string durationType)
    {
        durationType = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::chrono::duration<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        durationType = text;
        return true;
    }

    private static bool TryParseTypeId(string canonical, out string category)
    {
        category = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "Bedrock::typeid_t<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 1)
        {
            return false;
        }

        category = arguments[0].Trim();
        return category.Length > 0;
    }

    private static bool IsStrongOrdering(string canonical) =>
        string.Equals(
            NormalizeTypeName(canonical),
            "std::strong_ordering",
            StringComparison.Ordinal
        );

    private static bool IsFilesystemPath(string canonical) =>
        string.Equals(
            NormalizeTypeName(canonical),
            "std::filesystem::path",
            StringComparison.Ordinal
        );

    private static string CSharpMapValueTypeKind(AbiKind kind) =>
        kind == AbiKind.StringView ? "string" : CSharpMapKeyType(kind);

    private static bool TryMapPairElementKinds(
        string first,
        string second,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        out AbiKind keyKind,
        out AbiKind valueKind
    )
    {
        keyKind = AbiKind.Void;
        valueKind = AbiKind.Void;
        return TryMapMapScalarKind(first, enumUnderlyingByName, out keyKind)
            && TryMapMapScalarKind(second, enumUnderlyingByName, out valueKind);
    }

    private static bool TryMapMapScalarKind(
        string type,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        out AbiKind kind
    )
    {
        if (IsStringViewType(type) || IsStringType(type))
        {
            kind = AbiKind.StringView;
            return true;
        }

        if (
            TryMapEnumUnderlying(type, enumUnderlyingByName, out kind)
            || TryMapFundamental(type, out kind)
        )
        {
            return true;
        }

        if (IsPointerType(type))
        {
            kind = AbiKind.Opaque;
            return true;
        }

        kind = AbiKind.Void;
        return false;
    }

    private static bool TryParsePair(string canonical, out string first, out string second)
    {
        first = "";
        second = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::pair<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 2)
        {
            return false;
        }

        first = StripTopLevelQualifiers(arguments[0].Trim());
        second = StripTopLevelQualifiers(arguments[1].Trim());
        return first.Length > 0 && second.Length > 0;
    }

    private static bool TryMapMapEntryKinds(
        string surface,
        string mapKey,
        string mapValue,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlySet<string> destroyableDeclarationIds,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        VariantRegistry variants,
        out AbiKind keyKind,
        out AbiKind valueKind,
        out string? valueWrapper,
        out ArrayElementOwnership valueOwnership,
        out string? valueNative,
        out VariantAbiInfo? valueVariant,
        out string? reason
    )
    {
        keyKind = AbiKind.Void;
        valueKind = AbiKind.Void;
        valueWrapper = null;
        valueOwnership = ArrayElementOwnership.None;
        valueNative = null;
        valueVariant = null;
        reason = null;

        if (IsStringViewType(mapKey) || IsStringType(mapKey))
        {
            keyKind = AbiKind.StringView;
        }
        else if (
            !TryMapEnumUnderlying(mapKey, enumUnderlyingByName, out keyKind)
            && !TryMapFundamental(mapKey, out keyKind)
        )
        {
            if (!IsPointerType(mapKey))
            {
                reason = $"map key type '{mapKey}' is not supported";
                return false;
            }

            keyKind = AbiKind.Opaque;
        }

        if (IsStringViewType(mapValue) || IsStringType(mapValue))
        {
            valueKind = AbiKind.StringView;
        }
        else if (
            TryMapEnumUnderlying(mapValue, enumUnderlyingByName, out valueKind)
            || TryMapFundamental(mapValue, out valueKind)
        ) { }
        else if (IsPointerType(mapValue))
        {
            valueKind = AbiKind.Opaque;
        }
        else if (variants.TryGet(surface, NormalizeTypeName(mapValue), out var mapValueVariant))
        {
            valueKind = AbiKind.Opaque;
            valueOwnership = ArrayElementOwnership.VariantCopy;
            valueWrapper = mapValueVariant.WrapperType;
            valueNative = NormalizeTypeName(mapValue);
            valueVariant = mapValueVariant;
        }
        else if (
            TryResolveRecordWrapper(
                mapValue,
                declarationsByQualifiedName,
                declarationNames,
                destroyableDeclarationIds,
                false,
                out var mapRecordWrapper
            )
        )
        {
            valueKind = AbiKind.Opaque;
            valueOwnership = ArrayElementOwnership.RecordCopy;
            valueWrapper = mapRecordWrapper;
            valueNative = mapValue;
        }
        else
        {
            reason = $"map value type '{mapValue}' is not supported";
            return false;
        }

        return true;
    }

    private static bool TryParseUnorderedMap(string canonical, out string key, out string value)
    {
        key = "";
        value = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::unordered_map<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 2)
        {
            return false;
        }

        key = StripTopLevelQualifiers(arguments[0].Trim());
        value = StripTopLevelQualifiers(arguments[1].Trim());
        return key.Length > 0 && value.Length > 0;
    }

    private static bool TryParseUnorderedSet(string canonical, out string element)
    {
        element = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::unordered_set<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 1)
        {
            return false;
        }

        element = StripTopLevelQualifiers(arguments[0].Trim());
        return element.Length > 0;
    }

    private static bool TryParseReferenceWrapper(
        string canonical,
        out SharedWrapperKind wrapper,
        out string pointee
    )
    {
        wrapper = SharedWrapperKind.None;
        pointee = "";
        var text = NormalizeTypeName(canonical);
        if (
            text.StartsWith("gsl::not_null<", StringComparison.Ordinal)
            && text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return TryParseReferenceWrapper(
                text["gsl::not_null<".Length..^1].Trim(),
                out wrapper,
                out pointee
            );
        }

        (string Prefix, SharedWrapperKind Kind)[] prefixes =
        [
            ("OwnerPtr<", SharedWrapperKind.SharedPtr),
            ("StackRefResult<", SharedWrapperKind.SharedPtr),
            ("WeakRef<", SharedWrapperKind.WeakPtr),
            ("Bedrock::NonOwnerPointer<", SharedWrapperKind.NonOwnerPtr),
            ("NonOwnerPointer<", SharedWrapperKind.NonOwnerPtr),
        ];
        foreach (var (prefix, kind) in prefixes)
        {
            if (
                !text.StartsWith(prefix, StringComparison.Ordinal)
                || !text.EndsWith(">", StringComparison.Ordinal)
            )
            {
                continue;
            }

            var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
            if (arguments.Count != 1)
            {
                return false;
            }

            pointee = StripTopLevelQualifiers(arguments[0].Trim());
            if (pointee.Length == 0)
            {
                return false;
            }

            wrapper = kind;
            return true;
        }

        return false;
    }

    private static bool IsEntityContextGameRef(string pointee) =>
        pointee is "EntityContext" or "EntityContext const" or "EntityId";

    private static bool TryParseSharedWrapper(
        string canonical,
        out SharedWrapperKind wrapper,
        out string pointee
    )
    {
        wrapper = SharedWrapperKind.None;
        pointee = "";
        var text = NormalizeTypeName(canonical);
        string prefix;
        if (text.StartsWith("endstone::NotNull<", StringComparison.Ordinal))
        {
            prefix = "endstone::NotNull<";
            wrapper = SharedWrapperKind.NotNull;
        }
        else if (text.StartsWith("endstone::Nullable<", StringComparison.Ordinal))
        {
            prefix = "endstone::Nullable<";
            wrapper = SharedWrapperKind.Nullable;
        }
        else
        {
            return false;
        }

        if (!text.EndsWith(">", StringComparison.Ordinal))
        {
            wrapper = SharedWrapperKind.None;
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 1)
        {
            wrapper = SharedWrapperKind.None;
            return false;
        }

        pointee = StripTopLevelQualifiers(arguments[0].Trim());
        return pointee.Length > 0;
    }

    private static bool TryParseSharedPtr(string canonical, out string pointee)
    {
        pointee = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::shared_ptr<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 1)
        {
            return false;
        }

        pointee = StripTopLevelQualifiers(arguments[0].Trim());
        return pointee.Length > 0;
    }

    /// <summary>
    /// Recognizes <c>Core::PathBuffer&lt;std::string&gt;</c>. The wrapper has a single string
    /// member and no other state, so its size, alignment, and non-trivial return ABI equal
    /// <c>std::string</c>.
    /// </summary>
    private static bool TryParsePathBuffer(string canonical, out string stringType)
    {
        stringType = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "Core::PathBuffer<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
            || IsPointerOrReferenceType(canonical)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 1 || !IsStringType(arguments[0]))
        {
            return false;
        }

        stringType = "std::basic_string<char>";
        return true;
    }

    private static bool TryParseWeakPtr(string canonical, out string pointee)
    {
        pointee = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::weak_ptr<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count != 1)
        {
            return false;
        }

        pointee = StripTopLevelQualifiers(arguments[0].Trim());
        return pointee.Length > 0;
    }

    private static bool TryParseSpan(string canonical, out string element)
    {
        element = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "gsl::span<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1].Trim()).ToList();
        if (arguments.Count is < 1 or > 2)
        {
            return false;
        }

        if (
            arguments.Count == 2
            && !string.Equals(arguments[1].Trim(), "-1", StringComparison.Ordinal)
        )
        {
            return false;
        }

        element = arguments[0].Trim();
        if (
            element.StartsWith("gsl::not_null<", StringComparison.Ordinal)
            && element.EndsWith(">", StringComparison.Ordinal)
        )
        {
            element = element["gsl::not_null<".Length..^1].Trim();
        }

        return element.Length > 0;
    }

    private static bool TryParseBitset(string canonical, out int bits)
    {
        bits = 0;
        var text = canonical.Trim();
        const string prefix = "std::bitset<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        return int.TryParse(text[prefix.Length..^1].Trim(), out bits) && bits > 0 && bits <= 64;
    }

    private static bool TryParseUniquePtr(string canonical, out string pointee)
    {
        pointee = "";
        var text = NormalizeTypeName(canonical);
        const string prefix = "std::unique_ptr<";
        if (
            !text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var inner = text[prefix.Length..^1].Trim();
        var arguments = SplitTemplateArguments(inner).ToList();
        if (arguments.Count == 2)
        {
            // The symbol stream spells the default deleter explicitly.
            var expected = "std::default_delete<" + arguments[0].Trim() + ">";
            if (
                !string.Equals(
                    CompactTemplateName(NormalizeTypeName(arguments[1].Trim())),
                    CompactTemplateName(expected),
                    StringComparison.Ordinal
                )
            )
            {
                return false;
            }
        }
        else if (arguments.Count != 1)
        {
            // A custom deleter owns release semantics the shim cannot reproduce.
            return false;
        }

        pointee = StripTopLevelQualifiers(arguments[0].Trim());
        return pointee.Length > 0;
    }

    private static bool TryBuildField(
        DeclarationRecord declaration,
        MemberRecord field,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlySet<string> destroyableDeclarationIds,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        bool linkCarrier,
        bool linkCarrierMode,
        VariantRegistry variants,
        out AbiFunction getter,
        out AbiFunction? setter,
        out string? reason
    )
    {
        getter = null!;
        setter = null;
        reason = null;
        if (string.IsNullOrWhiteSpace(field.Name))
        {
            // An anonymous union or struct has no member name to spell; its own fields are
            // not separately recorded, so nothing can be projected for it.
            reason = "anonymous fields are not projected";
            return false;
        }

        var type = field.Type!;
        var text = type.Canonical.Trim();
        var kind = AbiKind.Void;
        var bitsetBits = 0;
        var addressOnly = IsUnnameableType(text);
        var nativeReturnText = text;
        var fieldWrapperType = (string?)null;
        var accessorCall = false;
        var uniquePtrField = false;
        if (addressOnly)
        {
            // An unnamed enum or anonymous union has no spelling the shim could cast to, so
            // the field is only exposed by address.
            kind = AbiKind.Opaque;
        }
        else if (IsStringViewType(text) || IsStringType(text))
        {
            kind = AbiKind.StringView;
        }
        else if (
            TryParseBitset(
                StripTopLevelQualifiers(text).TrimEnd().TrimEnd('&', ' '),
                out bitsetBits
            )
        )
        {
            // std::bitset is bit-packed; the member is aliased as the integer its storage
            // holds, matching what the shim reads and writes.
            kind =
                bitsetBits <= 8 ? AbiKind.U8
                : bitsetBits <= 16 ? AbiKind.U16
                : bitsetBits <= 32 ? AbiKind.U32
                : AbiKind.U64;
        }
        else if (
            !TryMapEnumUnderlying(text, enumUnderlyingByName, out kind)
            && !TryMapFundamental(text, out kind)
        )
        {
            string? pointee = null;
            if (
                linkCarrierMode
                && TryParseUniquePtr(text, out var uniquePointee)
                && declarationsByQualifiedName.TryGetValue(uniquePointee, out var uniqueDeclaration)
                && declarationNames.TryGetValue(uniqueDeclaration.Id, out var uniqueName)
            )
            {
                // A unique_ptr<T> field is exposed as a borrowed T*: the shim reads get()
                // and the managed getter wraps the pointer as a borrowed T.
                kind = AbiKind.Opaque;
                uniquePtrField = true;
                accessorCall = true;
                nativeReturnText = uniquePointee + "*";
                fieldWrapperType = "global::" + uniqueName.NamespaceName + "." + uniqueName.ClassName;
            }
            else if (
                !TryMapOpaque(
                    text,
                    declarationsByQualifiedName,
                    declarationNames,
                    out pointee,
                    out _
                )
            )
            {
                if (!IsByValueRecordType(text) && !IsArrayType(text))
                {
                    reason = $"field type '{text}' is not supported";
                    return false;
                }

                pointee = StripTopLevelQualifiers(text);
                // The value type cannot be projected, so the getter exposes the storage
                // address and a setter would have to guess the write spelling.
                addressOnly = true;
            }

            kind = AbiKind.Opaque;
            _ = pointee;
        }

        var name = string.IsNullOrWhiteSpace(field.Name) ? "value" : field.Name;
        getter = new AbiFunction
        {
            CppName = "hs_get_" + CSharpNaming.ShortHash(field.Id),
            Kind = AbiFunctionKind.Get,
            Surface = declaration.Surface,
            DeclarationId = declaration.Id,
            MemberId = field.Id,
            ClassCppName = declaration.QualifiedName,
            ClassName = declarationNames[declaration.Id],
            NativeMemberName = accessorCall ? field.Name + ".get" : field.Name,
            CSharpMemberName = TypeNames.Sanitize(name),
            ReturnKind = kind,
            NativeReturnType = nativeReturnText,
            ReturnWrapperType = fieldWrapperType,
            ReturnNullable = uniquePtrField,
            AccessorIsCall = accessorCall,
            Static = field.Static,
            FieldAddress = addressOnly,
            IsBitset = bitsetBits > 0,
            BitsetBits = bitsetBits,
        };

        if (
            addressOnly
            || uniquePtrField
            || (kind is AbiKind.StringView && !(linkCarrierMode && IsStringType(text)))
            || type.Const
            || IsConstType(text)
            || IsArrayType(text)
            || type.Kind == "reference"
            || IsReferenceType(text)
        )
        {
            // A reference field cannot be assigned through the wrapper. A unique_ptr field
            // would transfer ownership, and only link-carrier surfaces project string
            // fields' setters (the managed side marshals the value through UTF-8 bytes).
            return true;
        }

        if (
            !TryMapParameter(
                declaration.Surface,
                "value",
                text,
                declarationsByQualifiedName,
                declarationNames,
                destroyableDeclarationIds,
                enumUnderlyingByName,
                linkCarrier,
                symbolDispatch: false,
                variants,
                out var valueParameter,
                out _
            )
        )
        {
            return true;
        }

        if (
            valueParameter.Kind == AbiKind.Callback
            || valueParameter.Kind == AbiKind.Shared
            || valueParameter.IsOptional
            || valueParameter.IsVector
            || valueParameter.IsMap
        )
        {
            // Callback and optional fields are readable as opaque views; a setter would need
            // the hidden presence flag to be threaded through the field ABI.
            return true;
        }

        if (
            !linkCarrier
            && !IsPointerType(text)
            && !IsReferenceType(text)
            && IsByValueRecordType(text)
        )
        {
            // Copy assignment of a record field may call out-of-line native members.
            return true;
        }

        setter = new AbiFunction
        {
            CppName = "hs_set_" + CSharpNaming.ShortHash(field.Id),
            Kind = AbiFunctionKind.Set,
            Surface = declaration.Surface,
            DeclarationId = declaration.Id,
            MemberId = field.Id,
            ClassCppName = declaration.QualifiedName,
            ClassName = declarationNames[declaration.Id],
            NativeMemberName = field.Name,
            CSharpMemberName = TypeNames.Sanitize(name),
            ReturnKind = AbiKind.Void,
            NativeReturnType = "void",
            Static = field.Static,
            Parameters = [valueParameter],
        };
        return true;
    }

    private static bool TryParseSpanLike(
        string canonical,
        out string element,
        out VectorParameterKind kind
    )
    {
        element = "";
        kind = VectorParameterKind.Span;
        var text = canonical.Trim();
        string? prefix = null;
        foreach (var candidate in new[] { "gsl::span<", "buffer_span_mut<", "buffer_span<" })
        {
            if (text.StartsWith(candidate, StringComparison.Ordinal))
            {
                prefix = candidate;
                // A buffer_span stores {begin, end}, not {size, data}.
                kind =
                    candidate == "gsl::span<"
                        ? VectorParameterKind.Span
                        : VectorParameterKind.InitializerList;
                break;
            }
        }

        if (prefix is null)
        {
            if (!text.StartsWith("std::initializer_list<", StringComparison.Ordinal))
            {
                return false;
            }

            prefix = "std::initializer_list<";
            kind = VectorParameterKind.InitializerList;
        }

        if (!text.EndsWith(">", StringComparison.Ordinal))
        {
            return false;
        }

        var arguments = SplitTemplateArguments(text[prefix.Length..^1]).ToList();
        if (arguments.Count == 0)
        {
            return false;
        }

        // A static-extent gsl::span stores only the pointer, so it does not match the
        // dynamic two-word layout the shim builds. Leave those members as stubs.
        if (prefix == "gsl::span<" && arguments.Count > 1)
        {
            var extent = arguments[1].Trim();
            if (extent is not ("-1" or "std::dynamic_extent"))
            {
                return false;
            }
        }

        element = arguments[0];
        return !string.IsNullOrWhiteSpace(element);
    }

    private static bool TryMapParameter(
        string surface,
        string name,
        string canonical,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlySet<string> destroyableDeclarationIds,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        bool linkCarrier,
        bool symbolDispatch,
        VariantRegistry variants,
        out AbiParameter parameter,
        out string? reason
    )
    {
        parameter = null!;
        reason = null;
        if (string.IsNullOrWhiteSpace(canonical))
        {
            reason = "the parameter type is empty";
            return false;
        }

        var text = canonical.Trim();
        if (IsReferenceToPointerType(text))
        {
            // The callee writes back through the reference, which a pointer-sized ABI slot
            // cannot carry; the parameter is left to the stub.
            reason = $"reference to pointer parameter type '{text}' is not supported";
            return false;
        }

        var variantType = NormalizeTypeName(text);
        // A pointer to a variant is an out-slot, not the variant itself: the projection
        // rebuilds a value, which cannot stand in for the pointer the callee writes through.
        if (!IsPointerType(text) && variants.TryGet(surface, variantType, out var variantInfo))
        {
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Opaque,
                NativeType = variantType,
                NativePointee = variantType,
                IsReference = true,
                IsConst = true,
                WrapperType = variantInfo.WrapperType,
                VariantInfo = variantInfo,
            };
            return true;
        }

        if (IsMemberFunctionPointerType(text))
        {
            // A pointer-to-member-function is pointer-sized; the shim bit-casts it back
            // to the declared type at the call site.
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.ISize,
                NativeType = text,
            };
            return true;
        }

        // Defaulted placeholder arguments (nullptr / nullopt) carry no information across
        // the boundary: the shim supplies the literal at the call site and the C ABI omits
        // the slot, so managed callers never see these parameters.
        var placeholderName = StripTopLevelQualifiers(text);
        if (!IsReferenceType(text) && !IsPointerType(text))
        {
            if (placeholderName is "std::nullptr_t" or "nullptr_t")
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Placeholder,
                    NativeType = text,
                    SpecialValue = SpecialValueKind.Nullptr,
                };
                return true;
            }

            if (placeholderName is "std::nullopt_t" or "nullopt_t")
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Placeholder,
                    NativeType = text,
                    SpecialValue = SpecialValueKind.Nullopt,
                };
                return true;
            }
        }

        // gsl::not_null<T*> is a single-pointer struct with a defaulted copy constructor, so
        // it crosses the ABI exactly like T*. Only the pointer form unwraps; not_null of an
        // owning wrapper keeps that wrapper's ABI, which no plain pointer can stand in for.
        if (
            text.StartsWith("gsl::not_null<", StringComparison.Ordinal)
            && text.EndsWith(">", StringComparison.Ordinal)
        )
        {
            var notNullInner = text["gsl::not_null<".Length..^1].Trim();
            if (IsPointerType(notNullInner))
            {
                text = notNullInner;
            }
        }

        if (!IsPointerType(text) && TryParseSharedPtr(text, out var sharedPointee))
        {
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Shared,
                NativeType = NormalizeTypeName(text),
                NativePointee = sharedPointee,
                IsReference = IsReferenceType(text),
                IsConst = IsConstType(text),
            };
            return true;
        }

        if (!IsPointerType(text) && TryParseWeakPtr(text, out var weakPointee))
        {
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Shared,
                NativeType = NormalizeTypeName(text),
                NativePointee = weakPointee,
                IsWeakPtr = true,
                IsReference = IsReferenceType(text),
                IsConst = IsConstType(text),
            };
            return true;
        }

        if (
            !IsPointerType(text)
            && TryParseReferenceWrapper(text, out var parameterWrapper, out var parameterPointee)
        )
        {
            // OwnerPtr, StackRefResult, WeakRef and Bedrock::NonOwnerPointer all carry a
            // shared control block, so a parameter crosses the ABI as a shared handle just
            // like std::shared_ptr; only the shim-side unpacking differs. GameRefs for
            // EntityContext is not reached here: OwnerPtr<EntityContext> stores an
            // optional<EntityContext>, not a shared_ptr.
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Shared,
                NativeType = NormalizeTypeName(text),
                NativePointee = parameterPointee,
                IsWeakPtr = parameterWrapper == SharedWrapperKind.WeakPtr,
                SharedWrapper = parameterWrapper,
                IsGameRefParam = IsEntityContextGameRef(parameterPointee),
                IsReference = IsReferenceType(text),
                IsConst = IsConstType(text),
            };
            return true;
        }

        if (
            !IsPointerType(text)
            && !(IsReferenceType(text) && !IsRValueReference(text))
            && TryParseUniquePtr(text, out var uniquePointee)
        )
        {
            var uniqueWrapper = LookupWrapperType(
                uniquePointee,
                declarationsByQualifiedName,
                declarationNames
            );
            if (uniqueWrapper is null)
            {
                reason = $"unique_ptr parameter pointee '{uniquePointee}' has no generated wrapper";
                return false;
            }

            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Opaque,
                NativeType = NormalizeTypeName(text),
                NativePointee = uniquePointee,
                IsUniquePtrParam = true,
                WrapperType = uniqueWrapper,
            };
            return true;
        }

        var mapType = NormalizeTypeName(text);
        if (TryParseUnorderedMap(mapType, out var mapKey, out var mapValue))
        {
            if (
                !TryMapMapEntryKinds(
                    surface,
                    mapKey,
                    mapValue,
                    declarationsByQualifiedName,
                    declarationNames,
                    destroyableDeclarationIds,
                    enumUnderlyingByName,
                    variants,
                    out var mapKeyKind,
                    out var mapValueKind,
                    out var mapValueWrapper,
                    out var mapValueOwnership,
                    out var mapValueNative,
                    out var mapVariant,
                    out var mapReason
                )
            )
            {
                reason = mapReason;
                return false;
            }

            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.MapView,
                NativeType = mapType,
                IsMap = true,
                IsReference = IsReferenceType(text),
                IsConst = IsConstType(text),
                MapKeyKind = mapKeyKind,
                MapValueKind = mapValueKind,
                MapKeyNativeType = mapKey,
                MapValueNativeType = mapValueNative ?? mapValue,
                MapValueWrapperType = mapValueWrapper,
                MapValueOwnership = mapValueOwnership,
                VariantInfo = mapVariant,
            };
            return true;
        }

        // A span or initializer_list parameter is a two-word view over a caller-owned buffer.
        // Symbol dispatch can hand the buffer through unchanged, so the projection takes an
        // array instead of a generated C++ container.
        if (symbolDispatch && TryParseSpanLike(text, out var spanElement, out var spanKind))
        {
            var spanElementText = spanElement.Trim();
            if (
                spanElementText.StartsWith("gsl::not_null<", StringComparison.Ordinal)
                && spanElementText.EndsWith(">", StringComparison.Ordinal)
            )
            {
                var inner = spanElementText["gsl::not_null<".Length..^1].Trim();
                if (IsPointerType(inner))
                {
                    spanElementText = inner;
                }
            }

            if (IsStringViewType(spanElementText) || IsStringType(spanElementText))
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsVector = true,
                    VectorKind = spanKind,
                    VectorElementKind = AbiKind.StringView,
                    VectorElementType = spanElementText,
                };
                return true;
            }

            if (
                TryMapEnumUnderlying(spanElementText, enumUnderlyingByName, out var spanScalar)
                || TryMapFundamental(spanElementText, out spanScalar)
            )
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsVector = true,
                    VectorKind = spanKind,
                    VectorElementKind = spanScalar,
                    VectorElementType = spanElementText,
                };
                return true;
            }

            if (IsPointerType(spanElementText))
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsVector = true,
                    VectorKind = spanKind,
                    VectorElementKind = AbiKind.Opaque,
                    VectorElementType = spanElementText,
                    VectorElementOwnership = ArrayElementOwnership.None,
                };
                return true;
            }

            reason = $"span element type '{spanElementText}' is not supported";
            return false;
        }

        // A pointer to a vector is an out-parameter the callee fills; it crosses the ABI as a
        // plain pointer, not as a rebuilt container.
        if (
            !IsPointerType(text)
            && TryParseVector(text, out var vectorElement, out var vectorSpelling)
        )
        {
            if (IsStringViewType(vectorElement) || IsStringType(vectorElement))
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    IsVector = true,
                    VectorElementKind = AbiKind.StringView,
                    VectorElementType = vectorElement,
                };
                return true;
            }

            if (
                TryMapEnumUnderlying(vectorElement, enumUnderlyingByName, out var vectorKind)
                || TryMapFundamental(vectorElement, out vectorKind)
            )
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    IsVector = true,
                    VectorElementKind = vectorKind,
                    VectorElementType = vectorElement,
                };
                return true;
            }

            if (IsPointerType(vectorElement))
            {
                // Pointer elements keep their pointer bits and surface as nint[]. The spelling
                // keeps the pointee's const so the rebuilt vector converts to the parameter.
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    IsVector = true,
                    VectorElementKind = AbiKind.Opaque,
                    VectorElementType = vectorSpelling,
                    VectorElementOwnership = ArrayElementOwnership.None,
                };
                return true;
            }

            if (variants.TryGet(surface, NormalizeTypeName(vectorElement), out var vectorVariant))
            {
                var vectorVariantType = NormalizeTypeName(vectorElement);
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    IsVector = true,
                    VectorElementKind = AbiKind.Opaque,
                    VectorElementType = vectorVariantType,
                    VectorElementWrapperType = vectorVariant.WrapperType,
                    VectorElementOwnership = ArrayElementOwnership.VariantCopy,
                    VectorElementNativeType = vectorVariantType,
                    VariantInfo = vectorVariant,
                };
                return true;
            }

            if (
                TryParseOptional(vectorElement, out var optionalVectorRecord)
                && TryResolveInputRecordWrapper(
                    optionalVectorRecord,
                    declarationsByQualifiedName,
                    declarationNames,
                    out var optionalVectorWrapper
                )
            )
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    IsVector = true,
                    VectorElementKind = AbiKind.Opaque,
                    VectorElementType = optionalVectorRecord,
                    VectorElementWrapperType = optionalVectorWrapper,
                    VectorElementOwnership = ArrayElementOwnership.OptionalRecordCopy,
                    VectorElementNativeType = optionalVectorRecord,
                };
                return true;
            }

            if (
                TryResolveInputRecordWrapper(
                    vectorElement,
                    declarationsByQualifiedName,
                    declarationNames,
                    out var vectorRecordWrapper
                )
            )
            {
                // The shim rebuilds the vector element by element, so an element the carrier
                // declares non-copyable — or never declares at all — cannot be passed.
                if (
                    !declarationsByQualifiedName.TryGetValue(
                        vectorElement,
                        out var vectorElementDeclaration
                    )
                )
                {
                    reason =
                        $"vector element type '{vectorElement}' is not declared by the surface";
                    return false;
                }

                if (!vectorElementDeclaration.CopyConstructible)
                {
                    reason = $"vector element type '{vectorElement}' is not copy constructible";
                    return false;
                }

                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    IsVector = true,
                    VectorElementKind = AbiKind.Opaque,
                    VectorElementType = vectorElement,
                    VectorElementWrapperType = vectorRecordWrapper,
                    VectorElementOwnership = ArrayElementOwnership.RecordCopy,
                    VectorElementNativeType = vectorElement,
                };
                return true;
            }

            if (
                TryParsePair(vectorElement, out var pairFirst, out var pairSecond)
                && TryMapPairElementKinds(
                    pairFirst,
                    pairSecond,
                    enumUnderlyingByName,
                    out var pairKeyKind,
                    out var pairValueKind
                )
            )
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Vector,
                    NativeType = text,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    IsVector = true,
                    VectorElementKind = AbiKind.Opaque,
                    VectorElementType = vectorElement,
                    VectorElementWrapperType =
                        $"global::System.Collections.Generic.KeyValuePair<{CSharpMapKeyType(pairKeyKind)}, {CSharpMapValueTypeKind(pairValueKind)}>",
                    VectorElementOwnership = ArrayElementOwnership.PairCopy,
                    VectorPairKeyKind = pairKeyKind,
                    VectorPairValueKind = pairValueKind,
                    VectorPairKeyType = pairFirst,
                    VectorPairValueType = pairSecond,
                };
                return true;
            }

            reason = $"vector parameter type '{vectorElement}' is not supported";
            return false;
        }

        if (TryParseOptionalRef(text, out var optionalRefInner))
        {
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Opaque,
                NativeType = text,
                NativePointee = optionalRefInner,
                IsOptional = true,
                IsOptionalRef = true,
                OptionalRefInnerType = optionalRefInner,
                WrapperType = LookupWrapperType(
                    optionalRefInner,
                    declarationsByQualifiedName,
                    declarationNames
                ),
            };
            return true;
        }

        // A pointer to an optional is an out-slot; the projection builds a value.
        if (!IsPointerType(text) && TryParseOptional(text, out var optionalInner))
        {
            if (IsStringViewType(optionalInner) || IsStringType(optionalInner))
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.StringView,
                    NativeType = optionalInner,
                    IsOptional = true,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    OptionalInnerType = optionalInner,
                };
                return true;
            }

            if (
                TryMapEnumUnderlying(optionalInner, enumUnderlyingByName, out var optionalKind)
                || TryMapFundamental(optionalInner, out optionalKind)
            )
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = optionalKind,
                    NativeType = optionalInner,
                    IsOptional = true,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    OptionalInnerType = optionalInner,
                };
                return true;
            }

            if (
                TryParseTimePoint(optionalInner, out var optionalClock, out var optionalSystemClock)
            )
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.I64,
                    NativeType = optionalInner,
                    IsOptional = true,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    OptionalInnerType = optionalInner,
                    TimeConversion = optionalSystemClock
                        ? TimeConversion.SystemTimePoint
                        : TimeConversion.ClockTimePoint,
                    TimeClockType = optionalClock,
                };
                return true;
            }

            if (TryParseDuration(optionalInner, out var optionalDuration))
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.I64,
                    NativeType = optionalInner,
                    IsOptional = true,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    OptionalInnerType = optionalInner,
                    TimeConversion = TimeConversion.Duration,
                    TimeDurationType = optionalDuration,
                };
                return true;
            }

            if (TryParseTypeId(optionalInner, out var optionalTypeId))
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.U16,
                    NativeType = optionalInner,
                    IsOptional = true,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    OptionalInnerType = optionalInner,
                    SpecialValue = SpecialValueKind.TypeId,
                    SpecialValueType = optionalTypeId,
                };
                return true;
            }

            if (IsStrongOrdering(optionalInner))
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.I8,
                    NativeType = optionalInner,
                    IsOptional = true,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    OptionalInnerType = optionalInner,
                    SpecialValue = SpecialValueKind.StrongOrdering,
                };
                return true;
            }

            if (IsFilesystemPath(optionalInner))
            {
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.StringView,
                    NativeType = optionalInner,
                    IsOptional = true,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    OptionalInnerType = optionalInner,
                    SpecialValue = SpecialValueKind.Path,
                };
                return true;
            }

            if (variants.TryGet(surface, NormalizeTypeName(optionalInner), out var optionalVariant))
            {
                var optionalVariantType = NormalizeTypeName(optionalInner);
                parameter = new AbiParameter
                {
                    Name = name,
                    Kind = AbiKind.Opaque,
                    NativeType = optionalVariantType,
                    NativePointee = optionalVariantType,
                    IsOptional = true,
                    IsReference = IsReferenceType(text),
                    IsConst = IsConstType(text),
                    OptionalInnerType = optionalVariantType,
                    WrapperType = optionalVariant.WrapperType,
                    VariantInfo = optionalVariant,
                };
                return true;
            }

            if (!IsByValueRecordType(optionalInner))
            {
                reason = $"optional parameter type '{optionalInner}' is not supported";
                return false;
            }

            if (
                (
                    !declarationsByQualifiedName.TryGetValue(
                        optionalInner,
                        out var optionalDeclaration
                    )
                    && !declarationsByQualifiedName.TryGetValue(
                        CompactTemplateName(optionalInner),
                        out optionalDeclaration
                    )
                )
                || optionalDeclaration.Abstract
                || !optionalDeclaration.CopyConstructible
            )
            {
                reason =
                    $"optional record parameter '{optionalInner}' is abstract or not copy-constructible";
                return false;
            }

            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Opaque,
                NativeType = optionalInner,
                NativePointee = optionalInner,
                IsOptional = true,
                IsReference = IsReferenceType(text),
                IsConst = IsConstType(text),
                OptionalInnerType = optionalInner,
                IsOptionalRecord = true,
                WrapperType = LookupWrapperType(
                    optionalInner,
                    declarationsByQualifiedName,
                    declarationNames
                ),
            };
            return true;
        }

        if (IsStringViewType(text) || IsStringType(text))
        {
            var mutableString = IsNonConstLValueReference(text) && IsStringType(text);
            if (IsNonConstLValueReference(text) && !mutableString)
            {
                reason = "mutable string_view references are not supported";
                return false;
            }

            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.StringView,
                NativeType = text,
                IsRValueReference = IsRValueReference(text),
                IsMutableString = mutableString,
            };
            return true;
        }

        if (
            TryParseStdFunction(
                text,
                enumUnderlyingByName,
                out var callback,
                out var callbackReason
            )
        )
        {
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Callback,
                NativeType = text,
                Callback = callback,
            };
            return true;
        }

        if (callbackReason is not null && IsCallbackTypeName(text))
        {
            reason = callbackReason;
            return false;
        }

        if (
            TryMapEnumUnderlying(text, enumUnderlyingByName, out var kind)
            || TryMapFundamental(text, out kind)
        )
        {
            parameter = new AbiParameter
            {
                Name = name,
                Kind = kind,
                NativeType = text,
            };
            return true;
        }

        if (
            !IsPointerType(text)
            && TryParseTimePoint(text, out var parameterClock, out var parameterSystemClock)
        )
        {
            if (IsNonConstLValueReference(text))
            {
                reason = "mutable time references are not supported";
                return false;
            }

            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.I64,
                NativeType = text,
                TimeConversion = parameterSystemClock
                    ? TimeConversion.SystemTimePoint
                    : TimeConversion.ClockTimePoint,
                TimeClockType = parameterClock,
            };
            return true;
        }

        if (!IsPointerType(text) && TryParseDuration(text, out var parameterDuration))
        {
            if (IsNonConstLValueReference(text))
            {
                reason = "mutable duration references are not supported";
                return false;
            }

            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.I64,
                NativeType = text,
                TimeConversion = TimeConversion.Duration,
                TimeDurationType = parameterDuration,
            };
            return true;
        }

        if (TryParseTypeId(text, out var parameterTypeId))
        {
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.U16,
                NativeType = text,
                SpecialValue = SpecialValueKind.TypeId,
                SpecialValueType = parameterTypeId,
            };
            return true;
        }

        if (IsStrongOrdering(text))
        {
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.I8,
                NativeType = text,
                SpecialValue = SpecialValueKind.StrongOrdering,
            };
            return true;
        }

        if (IsFilesystemPath(text))
        {
            if (IsNonConstLValueReference(text))
            {
                reason = "mutable path references are not supported";
                return false;
            }

            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.StringView,
                NativeType = text,
                SpecialValue = SpecialValueKind.Path,
            };
            return true;
        }

        // A bitset travels as the integer its storage holds. A reference maps onto the same
        // value; a pointer does not and stays opaque. The storage is read, so a mutable
        // reference would lose the write back.
        var bitsetText = StripTopLevelQualifiers(text).TrimEnd();
        if (TryParseBitset(bitsetText.TrimEnd('&', ' '), out var bitsetBits))
        {
            if (IsNonConstLValueReference(text))
            {
                reason = "mutable bitset references are not supported";
                return false;
            }

            // Match the field width so a caller passes the same scalar type it reads back.
            parameter = new AbiParameter
            {
                Name = name,
                Kind =
                    bitsetBits <= 8 ? AbiKind.U8
                    : bitsetBits <= 16 ? AbiKind.U16
                    : bitsetBits <= 32 ? AbiKind.U32
                    : AbiKind.U64,
                NativeType = text,
                IsBitset = true,
                BitsetBits = bitsetBits,
            };
            return true;
        }

        if (
            TryMapOpaque(
                text,
                declarationsByQualifiedName,
                declarationNames,
                out var pointee,
                out var wrapperType
            )
        )
        {
            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Opaque,
                NativeType = text,
                NativePointee = pointee,
                IsReference = IsReferenceType(text),
                IsRValueReference = IsRValueReference(text),
                IsConst = IsConstType(text),
                WrapperType = wrapperType,
            };
            return true;
        }

        if (linkCarrier && IsByValueRecordType(text))
        {
            var byValueName = StripTopLevelQualifiers(text);
            if (!declarationsByQualifiedName.TryGetValue(byValueName, out var byValueDeclaration))
            {
                reason =
                    $"by-value record parameter '{byValueName}' is not a known bindable declaration";
                return false;
            }

            if (byValueDeclaration.Abstract)
            {
                reason = $"by-value record parameter '{byValueName}' is abstract";
                return false;
            }

            if (!byValueDeclaration.CopyConstructible)
            {
                reason = $"by-value record parameter '{byValueName}' is not copy-constructible";
                return false;
            }

            parameter = new AbiParameter
            {
                Name = name,
                Kind = AbiKind.Opaque,
                NativeType = text,
                NativePointee = byValueName,
                ByValueDeclarationId = byValueDeclaration.Id,
                IsByValueRecord = true,
                ByValueTriviallyCopyable = byValueDeclaration.TriviallyCopyable,
                ByValueTriviallyDestructible = byValueDeclaration.TriviallyDestructible,
                IsReference = true,
                IsConst = true,
                WrapperType = LookupWrapperType(
                    text,
                    declarationsByQualifiedName,
                    declarationNames
                ),
            };
            return true;
        }

        if (!linkCarrier && IsByValueRecordType(text))
        {
            reason =
                $"by-value record parameter '{text}' requires --link-carrier or --virtual-dispatch";
            return false;
        }

        reason = $"parameter type '{text}' is not supported";
        return false;
    }

    private static bool TryResolveInputRecordWrapper(
        string nativeType,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        out string wrapperType
    )
    {
        wrapperType = "";
        if (
            !declarationsByQualifiedName.TryGetValue(nativeType, out var declaration)
            || declaration.Access != "public"
            || declaration.Abstract
            || !declaration.CopyConstructible
            || !declarationNames.TryGetValue(declaration.Id, out var declarationName)
        )
        {
            return false;
        }

        wrapperType = "global::" + declarationName.NamespaceName + "." + declarationName.ClassName;
        return true;
    }

    private static bool TryResolveRecordWrapper(
        string nativeType,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlySet<string> destroyableDeclarationIds,
        bool allowAbstract,
        out string wrapperType
    )
    {
        wrapperType = "";
        if (
            !declarationsByQualifiedName.TryGetValue(nativeType, out var declaration)
            || declaration.Access != "public"
            || (!allowAbstract && declaration.Abstract)
            || (!allowAbstract && !declaration.CopyConstructible)
            || !destroyableDeclarationIds.Contains(declaration.Id)
            || !declarationNames.TryGetValue(declaration.Id, out var declarationName)
        )
        {
            return false;
        }

        wrapperType = "global::" + declarationName.NamespaceName + "." + declarationName.ClassName;
        return true;
    }

    private static string? LookupWrapperType(
        string text,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames
    )
    {
        var name = StripTopLevelQualifiers(text);
        while (
            name.EndsWith("&", StringComparison.Ordinal)
            || name.EndsWith("*", StringComparison.Ordinal)
        )
        {
            name = StripTopLevelQualifiers(name[..^1].TrimEnd());
        }

        return
            declarationsByQualifiedName.TryGetValue(name, out var declaration)
            && declarationNames.TryGetValue(declaration.Id, out var declarationName)
            ? "global::" + declarationName.NamespaceName + "." + declarationName.ClassName
            : null;
    }

    private static bool TryMapOpaque(
        string text,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        out string? pointee,
        out string? wrapperType
    )
    {
        pointee = null;
        wrapperType = null;
        if (!IsPointerOrReferenceType(text))
        {
            return false;
        }

        pointee = ExtractPointee(text);
        if (pointee.Length == 0)
        {
            return false;
        }

        // Only a single-level pointer or lvalue reference can carry a typed wrapper; deeper
        // indirection stays a raw nint so the ABI level is not silently collapsed.
        var core = StripTopLevelQualifiers(text);
        var isSinglePointer = core.EndsWith("*", StringComparison.Ordinal);
        var isRValueReference = core.EndsWith("&&", StringComparison.Ordinal);
        var isLValueReference = core.EndsWith("&", StringComparison.Ordinal) && !isRValueReference;
        if (isSinglePointer || isLValueReference || isRValueReference)
        {
            var suffixLength = isRValueReference ? 2 : 1;
            var wrapperPointee = StripTopLevelQualifiers(core[..^suffixLength].TrimEnd());
            if (
                !wrapperPointee.EndsWith("*", StringComparison.Ordinal)
                && !wrapperPointee.EndsWith("&", StringComparison.Ordinal)
                && declarationsByQualifiedName.TryGetValue(wrapperPointee, out var declaration)
                && declarationNames.TryGetValue(declaration.Id, out var name)
            )
            {
                wrapperType = "global::" + name.NamespaceName + "." + name.ClassName;
            }
        }

        return true;
    }

    private static bool IsCallbackTypeName(string text)
    {
        var core = NormalizeTypeName(text);
        return CallbackTypePrefixes.Any(prefix =>
            core.StartsWith(prefix, StringComparison.Ordinal)
        );
    }

    private static bool TryParseStdFunction(
        string canonical,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        out AbiCallback callback,
        out string? reason
    )
    {
        callback = null!;
        reason = null;
        var text = canonical.Trim();
        if (IsPointerType(text) || IsArrayType(text))
        {
            reason = $"callback type '{canonical}' is not supported";
            return false;
        }

        var core = NormalizeTypeName(text);
        var prefix = CallbackTypePrefixes.FirstOrDefault(candidate =>
            core.StartsWith(candidate, StringComparison.Ordinal)
            && core.EndsWith(">", StringComparison.Ordinal)
        );
        if (prefix is null)
        {
            reason = $"callback type '{canonical}' is not supported";
            return false;
        }

        var inner = core[prefix.Length..^1].Trim();
        var paren = -1;
        var depth = 0;
        for (var index = 0; index < inner.Length; index++)
        {
            switch (inner[index])
            {
                case '<':
                    depth++;
                    break;
                case '>':
                    depth--;
                    break;
                case '(' when depth == 0:
                    paren = index;
                    index = inner.Length;
                    break;
            }
        }

        if (paren < 0)
        {
            reason = $"callback type '{canonical}' is not supported";
            return false;
        }

        var returnType = inner[..paren].Trim();
        AbiKind returnKind;
        if (string.Equals(returnType, "void", StringComparison.Ordinal))
        {
            returnKind = AbiKind.Void;
        }
        else if (
            !TryMapEnumUnderlying(returnType, enumUnderlyingByName, out returnKind)
            && !TryMapFundamental(returnType, out returnKind)
        )
        {
            // String, pointer, reference, and record results need a richer callback ABI.
            reason = $"callback return type '{returnType}' is not supported";
            return false;
        }

        var close = inner.IndexOf(')', paren + 1);
        if (close < 0)
        {
            reason = $"callback type '{canonical}' is not supported";
            return false;
        }

        var arguments = new List<AbiCallbackArgument>();
        var argumentsText = inner[(paren + 1)..close].Trim();
        if (argumentsText.Length > 0)
        {
            foreach (var argumentText in SplitTemplateArguments(argumentsText))
            {
                if (
                    !TryMapCallbackArgument(
                        argumentText.Trim(),
                        enumUnderlyingByName,
                        out var argument,
                        out var argumentReason
                    )
                )
                {
                    reason = argumentReason;
                    return false;
                }

                arguments.Add(argument);
            }
        }

        callback = new AbiCallback
        {
            NativeType = core,
            ReturnNativeType = returnType,
            ReturnKind = returnKind,
            Arguments = arguments,
        };
        return true;
    }

    private static bool TryMapCallbackArgument(
        string canonical,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        out AbiCallbackArgument argument,
        out string? reason
    )
    {
        argument = null!;
        reason = null;
        var text = canonical.Trim();
        if (text.Length == 0)
        {
            reason = "the callback parameter type is empty";
            return false;
        }

        if (IsStringViewType(text) || IsStringType(text))
        {
            argument = new AbiCallbackArgument { NativeType = text, Kind = AbiKind.StringView };
            return true;
        }

        if (
            TryMapEnumUnderlying(text, enumUnderlyingByName, out var kind)
            || TryMapFundamental(text, out kind)
        )
        {
            argument = new AbiCallbackArgument { NativeType = text, Kind = kind };
            return true;
        }

        if (IsReferenceType(text) && IsConstType(text))
        {
            var inner = NormalizeTypeName(text);
            if (IsStringViewType(inner) || IsStringType(inner))
            {
                argument = new AbiCallbackArgument { NativeType = text, Kind = AbiKind.StringView };
                return true;
            }

            if (
                TryMapEnumUnderlying(inner, enumUnderlyingByName, out var referenceKind)
                || TryMapFundamental(inner, out referenceKind)
            )
            {
                argument = new AbiCallbackArgument { NativeType = text, Kind = referenceKind };
                return true;
            }
        }

        if (IsPointerType(text))
        {
            argument = new AbiCallbackArgument
            {
                NativeType = text,
                Kind = AbiKind.Opaque,
                IsPointer = true,
                IsConst = IsConstType(text),
            };
            return true;
        }

        if (IsReferenceType(text))
        {
            argument = new AbiCallbackArgument
            {
                NativeType = text,
                Kind = AbiKind.Opaque,
                IsReference = true,
                IsConst = IsConstType(text),
            };
            return true;
        }

        if (!IsByValueRecordType(text) || IsCallbackTypeName(text))
        {
            reason = $"callback parameter type '{text}' is not supported";
            return false;
        }

        argument = new AbiCallbackArgument { NativeType = text, Kind = AbiKind.Opaque };
        return true;
    }

    private static bool TryMapEnumUnderlying(
        string canonical,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        out AbiKind kind
    )
    {
        kind = AbiKind.Void;
        var text = canonical.Trim();
        if (text.StartsWith("const ", StringComparison.Ordinal))
        {
            text = text["const ".Length..].TrimStart();
        }

        if (text.EndsWith(" const", StringComparison.Ordinal))
        {
            text = text[..^" const".Length].TrimEnd();
        }

        return !IsPointerOrReferenceType(text)
            && enumUnderlyingByName.TryGetValue(text, out var underlying)
            && TryMapFundamental(underlying, out kind);
    }

    private static bool TryMapFundamental(string canonical, out AbiKind kind)
    {
        var text = canonical.Trim();
        if (text.StartsWith("const ", StringComparison.Ordinal))
        {
            text = text["const ".Length..].TrimStart();
        }

        if (text.EndsWith(" const", StringComparison.Ordinal))
        {
            text = text[..^" const".Length].TrimEnd();
        }

        kind = text switch
        {
            "void" => AbiKind.Void,
            "bool" => AbiKind.Bool,
            "char" or "signed char" or "int8_t" => AbiKind.I8,
            "unsigned char" or "uint8_t" or "char8_t" => AbiKind.U8,
            "short" or "short int" or "signed short" or "signed short int" or "int16_t" =>
                AbiKind.I16,
            "unsigned short" or "unsigned short int" or "uint16_t" => AbiKind.U16,
            "int" or "signed" or "signed int" or "int32_t" => AbiKind.I32,
            "unsigned" or "unsigned int" or "uint32_t" => AbiKind.U32,
            "long long" or "long long int" or "signed long long" or "int64_t" or "__int64" =>
                AbiKind.I64,
            "unsigned long long" or "unsigned long long int" or "uint64_t" or "unsigned __int64" =>
                AbiKind.U64,
            "size_t" or "std::size_t" => AbiKind.USize,
            "ptrdiff_t" or "std::ptrdiff_t" => AbiKind.ISize,
            "float" => AbiKind.F32,
            "double" => AbiKind.F64,
            _ => AbiKind.Void,
        };
        return kind != AbiKind.Void || string.Equals(text, "void", StringComparison.Ordinal);
    }

    private static bool IsPointerOrReferenceType(string canonical)
    {
        var text = StripTopLevelQualifiers(canonical);
        return text.EndsWith("&", StringComparison.Ordinal)
            || text.EndsWith("*", StringComparison.Ordinal);
    }

    internal static bool IsReferenceType(string canonical) =>
        StripTopLevelQualifiers(canonical).EndsWith("&", StringComparison.Ordinal);

    /// <summary>
    /// True for <c>T*&amp;</c> and <c>T* const&amp;</c>: a reference whose target is a pointer.
    /// The shim would have to hand the callee an addressable pointer to update in place.
    /// </summary>
    internal static bool IsReferenceToPointerType(string canonical)
    {
        var text = StripTopLevelQualifiers(canonical);
        while (text.EndsWith("&", StringComparison.Ordinal))
        {
            text = StripTopLevelQualifiers(text[..^1].TrimEnd());
        }

        return !string.Equals(text, StripTopLevelQualifiers(canonical), StringComparison.Ordinal)
            && text.EndsWith("*", StringComparison.Ordinal);
    }

    /// <summary>
    /// True when the type has no name the shim could write: an unnamed enum or an anonymous
    /// union is spelled with its source location. Only its address is usable.
    /// </summary>
    private static bool IsUnnameableType(string canonical) =>
        canonical.Contains("(unnamed", StringComparison.Ordinal)
        || canonical.Contains("(anonymous", StringComparison.Ordinal);

    internal static bool IsPointerType(string canonical) =>
        StripTopLevelQualifiers(canonical).EndsWith("*", StringComparison.Ordinal);

    /// <summary>
    /// True for <c>Core::PathBuffer&lt;T&gt;</c>. Its own header declares the members, but the
    /// type is only forward-declared where it is used, so callers cannot rely on them.
    /// </summary>
    internal static bool IsPathBufferType(string canonical) =>
        NormalizeTypeName(canonical)
            .TrimStart()
            .StartsWith("Core::PathBuffer<", StringComparison.Ordinal);

    internal static bool IsRValueReference(string canonical) =>
        StripTopLevelQualifiers(canonical).EndsWith("&&", StringComparison.Ordinal);

    /// <summary>
    /// A plain pointer-to-member-function value (for example
    /// <c>bool (CommandRegistry::*)(...)</c>). Its MSVC representation is a single
    /// pointer-sized value, so it crosses the ABI as <see cref="AbiKind.ISize"/> and the
    /// shim bit-casts between the two. References and pointers to such a pointer are
    /// excluded: their value is the address of the pointer object, not the pointer.
    /// </summary>
    internal static bool IsMemberFunctionPointerType(string canonical)
    {
        // The `::*)` marker must sit outside template arguments: a class such as
        // TypedStorageImpl<8, 8, bool (C::*)(...)> embeds a member pointer as payload and is
        // not itself one.
        var text = StripTopLevelQualifiers(canonical);
        var depth = 0;
        for (var index = 0; index + 3 < text.Length; index++)
        {
            switch (text[index])
            {
                case '<':
                    depth++;
                    continue;
                case '>':
                    depth--;
                    continue;
            }

            if (
                depth == 0
                && text[index] == ':'
                && text[index + 1] == ':'
                && text[index + 2] == '*'
                && text[index + 3] == ')'
            )
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsArrayType(string canonical) =>
        StripTopLevelQualifiers(canonical).Contains('[', StringComparison.Ordinal);

    private static bool IsByValueRecordType(string canonical)
    {
        var text = StripTopLevelQualifiers(canonical);
        if (
            text.Length == 0
            || string.Equals(text, "void", StringComparison.Ordinal)
            || text.Contains('(', StringComparison.Ordinal)
            || text.Contains(')', StringComparison.Ordinal)
            || text.Contains('[', StringComparison.Ordinal)
            || text.Contains(']', StringComparison.Ordinal)
            || text.Contains("...", StringComparison.Ordinal)
            || text.StartsWith("decltype", StringComparison.Ordinal)
            || text.EndsWith("*", StringComparison.Ordinal)
            || text.EndsWith("&", StringComparison.Ordinal)
        )
        {
            return false;
        }

        return true;
    }

    private static bool IsNonConstLValueReference(string canonical)
    {
        var text = canonical.Trim();
        if (
            !text.EndsWith("&", StringComparison.Ordinal)
            || text.EndsWith("&&", StringComparison.Ordinal)
        )
        {
            return false;
        }

        // The demangled spelling puts const on the referent (`T const&`), while headers
        // and the C++ printer may put it on the reference (`const T&`). Check both.
        var referent = text[..^1].TrimEnd();
        return !IsConstType(text) && !IsConstType(referent);
    }

    /// <summary>
    /// True when the type itself is const-qualified. A <c>const</c> that belongs to a template
    /// argument (<c>Upgrader&lt;A, B, const Custom&gt;</c>) does not qualify the parameter, and
    /// treating it as one turns a mutable reference into a const one at the call site.
    /// </summary>
    private static bool IsConstType(string canonical)
    {
        var text = canonical.Trim();
        var depth = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '<')
            {
                depth++;
                continue;
            }

            if (character == '>')
            {
                depth = Math.Max(0, depth - 1);
                continue;
            }

            if (
                depth != 0
                || character != 'c'
                || index + 5 > text.Length
                || !text.AsSpan(index, 5).SequenceEqual("const")
            )
            {
                continue;
            }

            var before = index == 0 ? ' ' : text[index - 1];
            var after = index + 5 >= text.Length ? ' ' : text[index + 5];
            if (!IsIdentifierChar(before) && !IsIdentifierChar(after))
            {
                return true;
            }

            index += 4;
        }

        return false;

        static bool IsIdentifierChar(char character) =>
            char.IsLetterOrDigit(character) || character == '_';
    }

    private static string ExtractPointee(string canonical)
    {
        var text = StripTopLevelQualifiers(canonical);
        while (
            text.EndsWith("&", StringComparison.Ordinal)
            || text.EndsWith("*", StringComparison.Ordinal)
        )
        {
            text = StripTopLevelQualifiers(text[..^1].TrimEnd());
        }

        return text;
    }

    /// <summary>
    /// True when the only parameter is the class type itself (optionally by reference), which
    /// makes the constructor a copy or move constructor. The class spelling is taken from the
    /// signature's canonical name because a template argument prints as <c>2ULL</c> in the
    /// declaration name but as <c>2</c> in a parameter type.
    /// </summary>
    /// <summary>
    /// A constructor of a template instance whose body the shim can compile. An implicit
    /// specialization carries the body on its instantiation pattern; a copy or move
    /// constructor copies the payload inline and still needs exported symbols, so it keeps
    /// the symbol route.
    /// </summary>
    /// <summary>
    /// Gives every parameter a distinct C++ name. The signature is the source of the names,
    /// and a repeated one would collide in the emitted declaration.
    /// </summary>
    private static void AssignUniqueParameterNames(List<AbiParameter> parameters)
    {
        // Locals the emitted bodies declare by name. A parameter of the same name would
        // shadow nothing in C# (the names are independent) but would collide in the shim.
        var used = new HashSet<string>(StringComparer.Ordinal)
        {
            "result",
            "hs_result",
            "hs_value",
            "hs_expected",
            "hs_text",
            "hs_id",
        };
        for (var index = 0; index < parameters.Count; index++)
        {
            var parameter = parameters[index];
            var baseName = string.IsNullOrWhiteSpace(parameter.Name)
                ? "arg" + index.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : parameter.Name;
            // A parameter whose name matches its own type shadows it in the shim body, where
            // the argument is cast to that type.
            if (
                string.Equals(
                    baseName,
                    TypeLeafName(parameter.NativeType),
                    StringComparison.Ordinal
                )
            )
            {
                baseName += "Value";
            }

            var name = baseName;
            var counter = 1;
            while (!used.Add(name))
            {
                name =
                    baseName + counter.ToString(System.Globalization.CultureInfo.InvariantCulture);
                counter++;
            }

            parameter.CppName = name;
        }
    }

    private static string TypeLeafName(string nativeType)
    {
        var text = StripTopLevelQualifiers(nativeType);
        while (
            text.EndsWith("*", StringComparison.Ordinal)
            || text.EndsWith("&", StringComparison.Ordinal)
        )
        {
            text = StripTopLevelQualifiers(text[..^1].TrimEnd());
        }

        return text[(text.LastIndexOf(':') + 1)..];
    }

    /// <summary>
    /// Copies the qualifiers the signature spelled but the projection does not carry: whether
    /// the parameter is an rvalue reference (a generated vector argument has to move), and the
    /// declared spelling a generated override has to repeat.
    /// </summary>
    private static void ApplySignatureQualifiers(
        List<AbiParameter> parameters,
        IReadOnlyList<ParameterInfo> signatureParameters
    )
    {
        for (var index = 0; index < parameters.Count && index < signatureParameters.Count; index++)
        {
            var declared = signatureParameters[index].Type?.Trim();
            if (string.IsNullOrWhiteSpace(declared))
            {
                continue;
            }

            parameters[index].DeclaredType = declared;
            parameters[index].IsRValueReference = IsRValueReference(declared);
        }
    }

    private static bool IsInlineBodyConstructor(
        DeclarationRecord declaration,
        MemberRecord constructor
    ) =>
        declaration.Template is not null
        && constructor.Inline
        && (constructor.Defined || IsPatternCallable(constructor))
        && !IsCopyOrMoveConstructor(constructor);

    /// <summary>
    /// A member whose body only exists on the instantiation pattern is called by name with
    /// the substituted types. A parameter would have to satisfy the callee's own constraints
    /// again (the members that take one are member templates, whose deduction is not
    /// reproducible from the recorded types), so only a parameterless member is admitted.
    /// </summary>
    private static bool IsPatternCallable(MemberRecord member) =>
        member.PatternDefined
        && !member.PatternTemplate
        && (
            member.Kind == "destructor"
            || (member.Signature is not null && member.Signature.Parameters.Count == 0)
        );

    /// <summary>
    /// <c>std::pop_heap</c> and <c>std::make_heap</c> copy elements, and so does
    /// <c>std::vector</c> growth. A class whose field is a sequence of a non-copyable record
    /// (a move-only element behind a user-declared destructor) therefore has inline bodies
    /// that do not compile even though the class itself does, so those members fall back to
    /// their game symbols.
    /// </summary>
    private static bool HasAlgorithmRequiringCopy(
        MemberRecord method,
        DeclarationRecord declaration,
        IReadOnlyDictionary<string, List<MemberRecord>> membersByDeclaration,
        IReadOnlyDictionary<string, DeclarationRecord> declarationsByQualifiedName
    )
    {
        if (method.Kind is not ("method" or "operator"))
        {
            return false;
        }

        if (!membersByDeclaration.TryGetValue(declaration.Id, out var members))
        {
            return false;
        }

        foreach (var member in members.Where(member => member.Kind == "field"))
        {
            var canonical = member.Type?.Canonical ?? "";
            if (
                !canonical.Contains("vector<", StringComparison.Ordinal)
                && !canonical.Contains("deque<", StringComparison.Ordinal)
            )
            {
                continue;
            }

            foreach (
                var part in SplitTemplateArguments(
                    canonical[(canonical.IndexOf('<') + 1)..canonical.LastIndexOf('>')]
                )
            )
            {
                var element = NormalizeTypeName(part);
                if (
                    declarationsByQualifiedName.TryGetValue(element, out var elementDeclaration)
                    && !elementDeclaration.CopyConstructible
                )
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// True only for the move constructor: the same shape as a copy constructor, but an
    /// rvalue-reference parameter. Its pattern body forwards with std::move, so it needs the
    /// pointee's move constructor rather than its copy constructor.
    /// </summary>
    private static bool IsMoveConstructor(MemberRecord member) =>
        IsCopyOrMoveConstructor(member)
        && member.Signature!.Parameters[0].Type.TrimEnd().EndsWith("&&", StringComparison.Ordinal);

    /// <summary>
    /// True only for a move assignment: the same shape as a copy assignment, but an
    /// rvalue-reference parameter and the name <c>operator=</c>. Its pattern body forwards
    /// with <c>std::move</c>, so it needs the payload's move assignment rather than its copy
    /// assignment.
    /// </summary>
    private static bool IsMoveAssignment(MemberRecord member) =>
        member.Name == "operator="
        && IsCopyOrMoveConstructor(member)
        && member.Signature!.Parameters[0].Type.TrimEnd().EndsWith("&&", StringComparison.Ordinal);

    /// <summary>
    /// Classes whose own copy assignment is declared — so every trait says assignable — but
    /// whose body cannot compile. <c>MolangScriptArg</c>'s inline <c>operator=</c> assigns a
    /// <c>std::variant</c> one of whose alternatives deletes its copy assignment under C++20,
    /// and the error surfaces inside the carrier header at every shim that calls it. Named
    /// from a build, like the payload tables: a declaration-level fact cannot see it.
    /// </summary>
    private static readonly HashSet<string> BrokenOwnCopyAssignments = new(
        StringComparer.Ordinal
    )
    {
        "MolangScriptArg",
    };

    /// <summary>
    /// The final template argument of a specialization, or null when the name does not end in
    /// an argument list. Nested arguments are tracked by their angle brackets.
    /// </summary>
    private static string? LastTemplateArgument(string spelling)
    {
        if (!spelling.EndsWith('>'))
        {
            return null;
        }

        var depth = 0;
        for (var index = spelling.Length - 1; index >= 0; index--)
        {
            if (spelling[index] == '>')
            {
                depth++;
                continue;
            }

            if (spelling[index] == '<')
            {
                depth--;
                continue;
            }

            var separates =
                spelling[index] == ','
                || (spelling[index] == ' ' && index > 0 && spelling[index - 1] == ',');
            if (!separates || depth != 1)
            {
                continue;
            }

            var argument = spelling[(index + 1)..^1].Trim();
            // A spelling can carry the tail of a signature after the argument list.
            var close = argument.LastIndexOf('>');
            if (close >= 0 && close < argument.Length - 1)
            {
                argument = argument[..(close + 1)].Trim();
            }
            return argument.Length > 0 ? argument : null;
        }

        return null;
    }

    private static bool IsCopyOrMoveConstructor(MemberRecord member)
    {
        if (member.Signature is null || member.Signature.Parameters.Count != 1)
        {
            return false;
        }

        var canonical = member.Signature.Canonical;
        var separator = canonical.LastIndexOf("::", StringComparison.Ordinal);
        if (separator <= 0)
        {
            return false;
        }

        var type = member.Signature.Parameters[0].Type.Trim();
        while (type.EndsWith("&", StringComparison.Ordinal))
        {
            type = type[..^1].TrimEnd();
        }

        // Only top-level qualifiers are removed; a `const` inside a template argument or a
        // member pointer signature is part of the type.
        type = StripTopLevelQualifiers(type).Trim();
        return string.Equals(type, canonical[..separator], StringComparison.Ordinal);
    }

    private static void CollectInheritedSymbolFields(
        string ownerId,
        long offsetBits,
        HashSet<string> path,
        int depth,
        IReadOnlyDictionary<string, List<BaseInfo>> basesByDeclaration,
        IReadOnlyDictionary<string, List<MemberRecord>> membersByDeclaration,
        Dictionary<string, (MemberRecord Field, long BitOffset)> fields
    )
    {
        if (depth > 8 || !basesByDeclaration.TryGetValue(ownerId, out var bases))
        {
            return;
        }

        foreach (var baseInfo in bases)
        {
            if (!path.Add(baseInfo.DeclarationId))
            {
                continue;
            }

            var baseOffsetBits = offsetBits + baseInfo.Offset * 8;
            if (membersByDeclaration.TryGetValue(baseInfo.DeclarationId, out var baseMembers))
            {
                foreach (
                    var field in baseMembers.Where(member =>
                        member.Kind == "field"
                        && member.Access == "public"
                        && !string.IsNullOrWhiteSpace(member.Name)
                    )
                )
                {
                    fields.TryAdd(field.Id, (field, baseOffsetBits + (field.BitOffset ?? 0)));
                }
            }

            CollectInheritedSymbolFields(
                baseInfo.DeclarationId,
                baseOffsetBits,
                path,
                depth + 1,
                basesByDeclaration,
                membersByDeclaration,
                fields
            );
            path.Remove(baseInfo.DeclarationId);
        }
    }

    private static bool TryPlanSymbolField(
        DeclarationRecord declaration,
        MemberRecord field,
        long bitOffset,
        string memberId,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        IReadOnlyDictionary<string, DeclarationRecord> publicDeclarationsByQualifiedName,
        IReadOnlyDictionary<string, string> enumUnderlyingByName,
        out AbiFunction getter,
        out AbiFunction? setter,
        out string? reason
    )
    {
        getter = null!;
        setter = null;
        reason = null;
        if (string.IsNullOrWhiteSpace(field.Name))
        {
            reason = "anonymous fields are not projected";
            return false;
        }

        // The frontend writes bitWidth for every field, zero when it is not a bitfield, and a
        // zero-width bitfield is unnamed padding. Only a positive width is a readable field.
        var bitfield = field.BitWidth > 0;

        if (field.Static)
        {
            if (field.Type is null || string.IsNullOrWhiteSpace(field.Type.Canonical))
            {
                reason = "the field type is unavailable";
                return false;
            }

            if (field.Symbol is null && field.Rva is null && field.Address is null)
            {
                reason = "the static field has no symbol in the IR";
                return false;
            }

            var staticCanonical = NormalizeTypeName(field.Type.Canonical);
            AbiKind staticKind;
            string? staticWrapperType = null;
            var staticFallback = false;
            if (
                TryMapEnumUnderlying(staticCanonical, enumUnderlyingByName, out staticKind)
                || TryMapFundamental(staticCanonical, out staticKind)
            ) { }
            else if (
                IsStringViewType(field.Type.Canonical)
                || IsStringType(field.Type.Canonical)
                || string.Equals(staticCanonical, "char[]", StringComparison.Ordinal)
            )
            {
                staticKind = AbiKind.StringView;
            }
            else if (IsPointerType(staticCanonical))
            {
                staticKind = AbiKind.Opaque;
            }
            else if (
                publicDeclarationsByQualifiedName.TryGetValue(
                    staticCanonical,
                    out var staticDeclaration
                ) && declarationNames.TryGetValue(staticDeclaration.Id, out var staticName)
            )
            {
                staticKind = AbiKind.Opaque;
                staticWrapperType =
                    "global::" + staticName.NamespaceName + "." + staticName.ClassName;
            }
            else
            {
                // The field offset or symbol is still useful even when the type cannot be
                // projected. Expose the storage address as a read-only nint.
                staticKind = AbiKind.Opaque;
                staticFallback = true;
            }

            getter = new AbiFunction
            {
                CppName = "hs_get_" + CSharpNaming.ShortHash(memberId + "#" + declaration.Id),
                Kind = AbiFunctionKind.Get,
                Surface = declaration.Surface,
                DeclarationId = declaration.Id,
                MemberId = memberId,
                ClassCppName = declaration.QualifiedName,
                ClassName = declarationNames[declaration.Id],
                NativeMemberName = field.Name,
                CSharpMemberName = TypeNames.Sanitize(field.Name),
                ReturnKind = staticKind,
                NativeReturnType = staticCanonical,
                ReturnWrapperType = staticWrapperType,
                FieldAddress = staticFallback,
                Static = true,
            };
            return true;
        }

        if (bitOffset < 0 || (!bitfield && bitOffset % 8 != 0))
        {
            reason = "the field has no byte-aligned offset";
            return false;
        }

        if (field.Type is null || string.IsNullOrWhiteSpace(field.Type.Canonical))
        {
            reason = "the field type is unavailable";
            return false;
        }

        var canonical = field.Type.Canonical.Trim();
        var isConst = IsConstType(canonical);
        AbiKind kind;
        var fallback = false;
        var bitsetBits = 0;
        if (
            TryMapEnumUnderlying(canonical, enumUnderlyingByName, out kind)
            || TryMapFundamental(canonical, out kind)
        ) { }
        else if (
            TryParseBitset(
                StripTopLevelQualifiers(canonical).TrimEnd().TrimEnd('&', ' '),
                out bitsetBits
            )
        )
        {
            // std::bitset is bit-packed; a byte-aligned field aliases the storage as an
            // integer of its size, which is what the shim reads and writes.
            kind =
                bitsetBits <= 8 ? AbiKind.U8
                : bitsetBits <= 16 ? AbiKind.U16
                : bitsetBits <= 32 ? AbiKind.U32
                : AbiKind.U64;
        }
        else if (IsPointerType(canonical))
        {
            kind = AbiKind.Opaque;
        }
        else
        {
            // The offset is known, so expose the field storage as a read-only nint even
            // when the value type itself cannot be projected.
            kind = AbiKind.Opaque;
            fallback = true;
        }

        // A bitfield is only readable as the scalar its bits encode.
        if (bitfield && fallback)
        {
            reason = "the bitfield type is not supported by symbol dispatch";
            return false;
        }

        var className = declarationNames[declaration.Id];
        getter = new AbiFunction
        {
            CppName = "hs_get_" + CSharpNaming.ShortHash(memberId + "#" + declaration.Id),
            Kind = AbiFunctionKind.Get,
            Surface = declaration.Surface,
            DeclarationId = declaration.Id,
            MemberId = memberId,
            ClassCppName = declaration.QualifiedName,
            ClassName = className,
            NativeMemberName = field.Name,
            CSharpMemberName = TypeNames.Sanitize(field.Name),
            ReturnKind = kind,
            NativeReturnType = canonical,
            FieldBitOffset = bitOffset,
            FieldBitWidth = bitfield ? (int)field.BitWidth!.Value : null,
            FieldAddress = fallback,
            IsBitset = bitsetBits > 0,
            BitsetBits = bitsetBits,
        };
        if (!isConst && !fallback)
        {
            setter = new AbiFunction
            {
                CppName = "hs_set_" + CSharpNaming.ShortHash(memberId + "#" + declaration.Id),
                Kind = AbiFunctionKind.Set,
                Surface = declaration.Surface,
                DeclarationId = declaration.Id,
                MemberId = memberId,
                ClassCppName = declaration.QualifiedName,
                ClassName = className,
                NativeMemberName = field.Name,
                CSharpMemberName = TypeNames.Sanitize(field.Name),
                ReturnKind = AbiKind.Void,
                NativeReturnType = "void",
                FieldBitOffset = bitOffset,
                FieldBitWidth = bitfield ? (int)field.BitWidth!.Value : null,
                Parameters =
                [
                    new AbiParameter
                    {
                        Name = "value",
                        Kind = kind,
                        NativeType = canonical,
                        IsBitset = bitsetBits > 0,
                        BitsetBits = bitsetBits,
                    },
                ],
            };
        }

        return true;
    }

    /// <summary>
    /// Symbol dispatch calls through a raw function pointer without compiling against the
    /// declaring header. Only parameters and returns that can be expressed by pointer bits or
    /// fixed-width scalars are safe; records are passed as <c>void*</c>, never by value.
    /// </summary>
    private static bool IsSymbolDispatchSupported(
        AbiFunction function,
        IReadOnlyDictionary<string, DeclarationRecord> symbolByValueReturns,
        IReadOnlyDictionary<string, DeclarationRecord> symbolVectorElements,
        IReadOnlyDictionary<string, DeclarationRecord> symbolOptionalRecords,
        out string? reason
    )
    {
        reason = null;
        if (
            function.VariantInfo is not null
            || function.CallableInfo is not null
            || function.VariantOp != VariantOp.None
            || function.CallableOp != CallableOp.None
        )
        {
            reason = "variants and callable wrappers are not supported by symbol dispatch";
            return false;
        }

        var ownedRecordReturn =
            function.ReturnOwned
            && function.ReturnKind == AbiKind.Opaque
            && !IsSingleLevelPointerOrReference(function.NativeReturnType);
        var optionalRefReturn =
            function.ReturnOptional
            && function.ReturnKind == AbiKind.Opaque
            && !function.ReturnOwned;
        var optionalValueReturn =
            function.ReturnOptional
            && !optionalRefReturn
            && (
                function.ReturnKind == AbiKind.StringView
                || IsSymbolScalarKind(function.ReturnKind)
                || function.ReturnOptionalRecord
            );
        if (
            function.ReturnExpected
            || (function.ReturnOptional && !optionalRefReturn && !optionalValueReturn)
            || (function.ReturnOwned && !ownedRecordReturn && !function.ReturnUniquePtr)
            || function.SharedWrapper
                is not (
                    SharedWrapperKind.None
                    or SharedWrapperKind.SharedPtr
                    or SharedWrapperKind.WeakPtr
                    or SharedWrapperKind.NonOwnerPtr
                )
            || function.TimeConversion != TimeConversion.None
            || function.SpecialValue != SpecialValueKind.None
            || function.MapKeyKind != AbiKind.Void
            || function.MapValueKind != AbiKind.Void
        )
        {
            reason = "the return type needs a generated C++ type";
            return false;
        }

        if (
            function.ReturnArray
            && !IsSymbolVectorElementSupported(
                function.ArrayElementKind,
                function.ArrayElementOwnership,
                function.ArrayElementNativeType,
                symbolVectorElements
            )
        )
        {
            reason = "the vector element type is not supported by symbol dispatch";
            return false;
        }

        switch (function.ReturnKind)
        {
            case AbiKind.Void:
            case AbiKind.Bool:
            case AbiKind.I8:
            case AbiKind.U8:
            case AbiKind.I16:
            case AbiKind.U16:
            case AbiKind.I32:
            case AbiKind.U32:
            case AbiKind.I64:
            case AbiKind.U64:
            case AbiKind.USize:
            case AbiKind.ISize:
            case AbiKind.F32:
            case AbiKind.F64:
            case AbiKind.StringView:
            case AbiKind.ArrayView:
            case AbiKind.Shared:
                break;
            case AbiKind.Opaque:
                if (
                    !ownedRecordReturn
                    && !optionalRefReturn
                    && !IsSingleLevelPointerOrReference(function.NativeReturnType)
                )
                {
                    reason = "by-value record returns are not supported by symbol dispatch";
                    return false;
                }

                break;
            default:
                reason = "the return type is not supported by symbol dispatch";
                return false;
        }

        foreach (var parameter in function.Parameters)
        {
            // Placeholders are supplied by the shim itself and never cross the C ABI.
            if (parameter.Kind == AbiKind.Placeholder)
            {
                continue;
            }

            var optionalRefParameter = parameter.IsOptionalRef && parameter.Kind == AbiKind.Opaque;
            var optionalRecordParameter =
                parameter.IsOptional
                && !optionalRefParameter
                && parameter.IsOptionalRecord
                && parameter.OptionalInnerType is { } optionalInner
                && symbolOptionalRecords.ContainsKey(
                    CompactTemplateName(StripTopLevelQualifiers(optionalInner))
                );
            var optionalValueParameter =
                parameter.IsOptional
                && !optionalRefParameter
                && (
                    parameter.Kind == AbiKind.StringView
                    || IsSymbolScalarKind(parameter.Kind)
                    || optionalRecordParameter
                );
            if (
                (parameter.IsOptional && !optionalRefParameter && !optionalValueParameter)
                || (parameter.IsOptionalRef && !optionalRefParameter)
                || parameter.IsUniquePtrParam
                || parameter.IsMap
                || parameter.VariantInfo is not null
                || parameter.Callback is not null
                || parameter.TimeConversion != TimeConversion.None
                || parameter.SpecialValue != SpecialValueKind.None
            )
            {
                reason = "the parameter needs a generated C++ type";
                return false;
            }

            if (optionalRefParameter)
            {
                continue;
            }

            if (parameter.IsVector)
            {
                // A by-value vector parameter is destroyed by the callee under the MSVC ABI;
                // the shim's local vector would then be destroyed twice. References and
                // pointers stay owned by the shim for the duration of the call. A span or an
                // initializer_list owns nothing, so by-value is exactly what the callee takes.
                if (
                    parameter.VectorKind == VectorParameterKind.Vector
                    && !IsReferenceType(parameter.NativeType)
                    && !IsPointerType(parameter.NativeType)
                )
                {
                    reason = "by-value vector parameters are not supported by symbol dispatch";
                    return false;
                }

                if (
                    !IsSymbolVectorElementSupported(
                        parameter.VectorElementKind,
                        parameter.VectorElementOwnership,
                        parameter.VectorElementNativeType,
                        symbolVectorElements
                    )
                )
                {
                    reason = "the vector element type is not supported by symbol dispatch";
                    return false;
                }

                continue;
            }

            switch (parameter.Kind)
            {
                case AbiKind.Bool:
                case AbiKind.I8:
                case AbiKind.U8:
                case AbiKind.I16:
                case AbiKind.U16:
                case AbiKind.I32:
                case AbiKind.U32:
                case AbiKind.I64:
                case AbiKind.U64:
                case AbiKind.USize:
                case AbiKind.ISize:
                case AbiKind.F32:
                case AbiKind.F64:
                case AbiKind.Shared:
                case AbiKind.Placeholder:
                    break;
                case AbiKind.StringView:
                    if (
                        !IsStringType(parameter.NativeType)
                        && !IsStringViewType(parameter.NativeType)
                    )
                    {
                        reason = "only std::string and std::string_view parameters are supported";
                        return false;
                    }

                    break;
                case AbiKind.Opaque:
                    if (optionalRecordParameter)
                    {
                        break;
                    }

                    if (parameter.IsByValueRecord)
                    {
                        if (
                            parameter.NativePointee is null
                            || !symbolByValueReturns.TryGetValue(
                                parameter.NativePointee,
                                out var byValueRecord
                            )
                        )
                        {
                            reason = "the by-value record parameter has no eligible layout";
                            return false;
                        }

                        // The callee destroys non-trivial by-value parameters. A byte copy of
                        // an owning record would then release the same resources as the source,
                        // so those parameters are copied through the record's copy constructor.
                        if (
                            !byValueRecord.TriviallyDestructible && !byValueRecord.CopyConstructible
                        )
                        {
                            reason = "by-value record parameter is not copy-constructible";
                            return false;
                        }

                        break;
                    }

                    if (!IsSingleLevelPointerOrReference(parameter.NativeType))
                    {
                        reason = "by-value record parameters are not supported by symbol dispatch";
                        return false;
                    }

                    break;
                default:
                    reason = "the parameter type is not supported by symbol dispatch";
                    return false;
            }
        }

        return true;
    }

    private static bool TryResolveSymbolOptionalRecord(
        string inner,
        IReadOnlyDictionary<string, DeclarationRecord> symbolOptionalRecords,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        out DeclarationRecord record,
        out string wrapperType
    )
    {
        record = null!;
        wrapperType = "";
        var name = CompactTemplateName(StripTopLevelQualifiers(inner));
        if (!symbolOptionalRecords.TryGetValue(name, out var found))
        {
            return false;
        }

        if (!declarationNames.TryGetValue(found.Id, out var declarationName))
        {
            return false;
        }

        record = found;
        wrapperType = "global::" + declarationName.NamespaceName + "." + declarationName.ClassName;
        return true;
    }

    /// <summary>
    /// Resolves an optional payload that is not trivially copyable. Only records already
    /// eligible for a by-value return (layout, destructor symbol) qualify; the shim copies
    /// the payload with its copy constructor and destroys the original.
    /// </summary>
    private static bool TryResolveSymbolOptionalCopyRecord(
        string inner,
        IReadOnlyDictionary<string, DeclarationRecord> symbolByValueReturns,
        IReadOnlyDictionary<string, DeclarationName> declarationNames,
        out DeclarationRecord record,
        out string wrapperType
    )
    {
        record = null!;
        wrapperType = "";
        var name = CompactTemplateName(StripTopLevelQualifiers(inner));
        if (!symbolByValueReturns.TryGetValue(name, out var found) || found.TriviallyCopyable)
        {
            return false;
        }

        if (!declarationNames.TryGetValue(found.Id, out var declarationName))
        {
            return false;
        }

        record = found;
        wrapperType = "global::" + declarationName.NamespaceName + "." + declarationName.ClassName;
        return true;
    }

    internal static bool IsSymbolScalarKind(AbiKind kind) =>
        kind
            is AbiKind.Bool
                or AbiKind.I8
                or AbiKind.U8
                or AbiKind.I16
                or AbiKind.U16
                or AbiKind.I32
                or AbiKind.U32
                or AbiKind.I64
                or AbiKind.U64
                or AbiKind.USize
                or AbiKind.ISize
                or AbiKind.F32
                or AbiKind.F64;

    private static bool IsSymbolVectorElementSupported(
        AbiKind elementKind,
        ArrayElementOwnership ownership,
        string? elementNativeType,
        IReadOnlyDictionary<string, DeclarationRecord> symbolVectorElements
    )
    {
        switch (elementKind)
        {
            case AbiKind.StringView:
                return true;
            case AbiKind.Opaque:
                return ownership switch
                {
                    // A single-level pointer element keeps its pointer bits.
                    ArrayElementOwnership.None => true,
                    // The shim copies record elements into an aligned byte blob.
                    ArrayElementOwnership.RecordCopy => elementNativeType is not null
                        && symbolVectorElements.ContainsKey(elementNativeType),
                    _ => false,
                };
            case AbiKind.Bool:
                // std::vector<bool> is a bit-packed specialization.
                return false;
            case AbiKind.I8:
            case AbiKind.U8:
            case AbiKind.I16:
            case AbiKind.U16:
            case AbiKind.I32:
            case AbiKind.U32:
            case AbiKind.I64:
            case AbiKind.U64:
            case AbiKind.USize:
            case AbiKind.ISize:
            case AbiKind.F32:
            case AbiKind.F64:
                return true;
            default:
                return false;
        }
    }

    private static bool IsSingleLevelPointerOrReference(string canonical)
    {
        var core = StripTopLevelQualifiers(canonical);
        var isPointer = core.EndsWith("*", StringComparison.Ordinal);
        var isRValueReference = core.EndsWith("&&", StringComparison.Ordinal);
        var isLValueReference = core.EndsWith("&", StringComparison.Ordinal) && !isRValueReference;
        if (!isPointer && !isLValueReference)
        {
            return false;
        }

        var pointee = StripTopLevelQualifiers(core[..^1].TrimEnd());
        return pointee.Length > 0
            && !pointee.EndsWith("*", StringComparison.Ordinal)
            && !pointee.EndsWith("&", StringComparison.Ordinal)
            && !pointee.Contains('(', StringComparison.Ordinal);
    }
}
