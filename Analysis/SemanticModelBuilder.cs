using FireURQ.Porter.AST;

namespace FireURQ.Porter.Analysis;

public static class SemanticModelBuilder
{
    public static SemanticUnit Build(DelphiUnit unit)
    {
        var classes = new List<SemanticClass>();
        var interfaces = new List<SemanticInterface>();
        var types = new List<SemanticType>();
        var constants = new List<SemanticConstant>();
        var variables = new List<SemanticVariable>();
        var functions = new List<SemanticFunction>();

        var fullClassNames = unit.Declarations
            .OfType<DelphiClass>()
            .Where(value => value.Members.Count > 0)
            .Select(value => value.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var fullInterfaceNames = unit.Declarations
            .OfType<DelphiInterface>()
            .Where(value => !value.IsForward)
            .Select(value => value.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var declaration in unit.Declarations)
        {
            switch (declaration)
            {
                case DelphiClass value:
                    if (value.Members.Count == 0 &&
                        fullClassNames.Contains(value.Name))
                    {
                        break;
                    }

                    classes.Add(BuildClass(value));
                    break;

                case DelphiInterface value:
                    if (value.IsForward &&
                        fullInterfaceNames.Contains(value.Name))
                    {
                        break;
                    }

                    interfaces.Add(BuildInterface(value));
                    break;

                case DelphiProcedureType value:
                    types.Add(
                        new SemanticType(
                            value.Name,
                            "Procedure",
                            string.Empty,
                            UnitName: unit.Name,
                            ProcedureType: new SemanticProcedureType(
                                value.Parameters.Select(parameter =>
                                    new SemanticParameter(
                                        parameter.Name,
                                        parameter.Type,
                                        parameter.Kind.ToString())).ToList(),
                                value.ReturnType,
                                value.IsProcedure,
                                value.IsMethodOfObject,
                                value.CallingConvention)));
                    break;

                case DelphiType value:
                    types.Add(
                        new SemanticType(
                            value.Name,
                            value.Kind.ToString(),
                            value.Definition,
                            value.Fields?
                                .Select(field =>
                                    new SemanticField(
                                        field.Name,
                                        field.Type))
                                .ToList(),
                            VariantPart: value.VariantPart is null
                                ? null
                                : new SemanticVariantPart(
                                    value.VariantPart.TagFieldName,
                                    value.VariantPart.TagType,
                                    value.VariantPart.Variants
                                        .Select(variant =>
                                            new SemanticVariant(
                                                variant.Labels,
                                                variant.Fields
                                                    .Select(field =>
                                                        new SemanticField(
                                                            field.Name,
                                                            field.Type))
                                                    .ToList()))
                                        .ToList())) { IsPacked = value.IsPacked });
                    break;

                case DelphiConst value:
                    constants.Add(
                        new SemanticConstant(
                            value.Name,
                            value.Type,
                            value.Value) { IsResourceString = value.IsResourceString });
                    break;

                case DelphiVariable value:
                    variables.Add(
                        new SemanticVariable(
                            value.Name,
                            value.Type,
                            value.ProcedureType is null
                                ? null
                                : new SemanticProcedureType(
                                    value.ProcedureType.Parameters
                                        .Select(BuildParameter).ToList(),
                                    value.ProcedureType.ReturnType,
                                    value.ProcedureType.IsProcedure,
                                    value.ProcedureType.IsMethodOfObject,
                                    value.ProcedureType.CallingConvention)));
                    break;

                case DelphiFunction value:
                    functions.Add(BuildFunction(value));
                    break;
            }
        }

        return new SemanticUnit(
            unit.Name,
            unit.Uses,
            classes,
            interfaces,
            types,
            constants,
            variables,
            functions);
    }

    private static SemanticClass BuildClass(DelphiClass value)
    {
        var members = value.Members.Select(BuildMember).ToList();

        return new SemanticClass(
            value.Name,
            value.BaseType,
            members)
        {
            AncestorTypes = value.AncestorTypes
        };
    }

    private static SemanticInterface BuildInterface(DelphiInterface value)
    {
        var members = value.Members.Select(BuildMember).ToList();

        return new SemanticInterface(
            value.Name,
            value.BaseType,
            members);
    }

    private static SemanticMember BuildMember(DelphiClassMember member)
    {
        return member.Node switch
        {
            DelphiField field =>
                new SemanticMember(
                    field.Name,
                    SemanticMemberKind.Field,
                    field.Type,
                    member.Visibility.ToString(),
                    Array.Empty<SemanticParameter>(),
                    false),

            DelphiFunction function =>
                new SemanticMember(
                    function.Name,
                    SemanticMemberKind.Method,
                    function.IsProcedure ? string.Empty : function.ReturnType,
                    member.Visibility.ToString(),
                    function.Parameters.Select(BuildParameter).ToList(),
                    false)
                {
                    IsConstructor = function.IsConstructor,
            IsDestructor = function.IsDestructor,
            IsClassMethod = function.IsClassMethod,
                    Modifiers = function.Modifiers
                },

            DelphiProperty property =>
                new SemanticMember(
                    property.Name,
                    SemanticMemberKind.Property,
                    property.Type,
                    member.Visibility.ToString(),
                    property.Parameters.Select(BuildParameter).ToList(),
                    property.IsDefault,
                    property.ReadAccessor,
                    property.WriteAccessor),

            DelphiMethodResolution resolution =>
                new SemanticMember(
                    resolution.InterfaceMethod,
                    SemanticMemberKind.MethodResolution,
                    resolution.ImplementationMethod,
                    member.Visibility.ToString(),
                    Array.Empty<SemanticParameter>(),
                    false),

            _ => throw new InvalidOperationException(
                "Unsupported Delphi class member: " +
                member.Node.GetType().Name)
        };
    }

    internal static SemanticFunction BuildFunction(DelphiFunction function)
    {
        return new SemanticFunction(
            function.Name,
            function.Parameters.Select(BuildParameter).ToList(),
            function.ReturnType,
            function.IsProcedure,
            function.LocalVariables
                .Select(variable =>
                    new SemanticVariable(
                        variable.Name,
                        variable.Type,
                        AbsoluteTarget: variable.AbsoluteTarget))
                .ToList())
        {
            IsConstructor = function.IsConstructor,
            IsDestructor = function.IsDestructor,
            IsClassMethod = function.IsClassMethod,
            Modifiers = function.Modifiers,
            LocalConstants = function.LocalConstants,
            LocalFunctions = function.LocalFunctions
        };
    }

    private static SemanticParameter BuildParameter(DelphiParameter parameter)
    {
        return new SemanticParameter(
            parameter.Name,
            parameter.Type,
            parameter.Kind.ToString()) { DefaultValue = parameter.DefaultValue };
    }
}