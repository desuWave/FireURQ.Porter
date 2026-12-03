using FireURQ.Porter.AST;
using FireURQ.Porter.Lexer;

namespace FireURQ.Porter.Parser;

public sealed class DelphiParser
{
    private readonly IReadOnlyList<LexerToken> _tokens;
    private int _position;

    public DelphiParser(
        IReadOnlyList<LexerToken> tokens)
    {
        _tokens = tokens;
    }

    // ========================================================
    // UNIT
    // ========================================================

    public DelphiUnit ParseUnit()
    {
        ExpectKeyword("unit");

        string name =
            ExpectIdentifier();

        ExpectSymbol(";");

        var uses =
            new List<string>();

        var declarations =
            new List<DelphiNode>();

        // ----------------------------------------------------
        // INTERFACE SECTION
        // ----------------------------------------------------

        if (MatchKeyword("interface"))
        {
            uses.AddRange(ParseUses());

            ParseDeclarationSection(
                declarations,
                readBodies: false,
                stopAtImplementation: true);
        }
        else
        {
            uses.AddRange(ParseUses());

            ParseDeclarationSection(
                declarations,
                readBodies: false,
                stopAtImplementation: true);
        }

        // ----------------------------------------------------
        // IMPLEMENTATION SECTION
        // ----------------------------------------------------

        if (MatchKeyword("implementation"))
        {
            uses.AddRange(ParseUses());

            ParseDeclarationSection(
                declarations,
                readBodies: true,
                stopAtImplementation: false);
        }

        return new DelphiUnit(
            name,
            uses,
            declarations);
    }

    // ========================================================
    // DECLARATION SECTION
    // ========================================================

    private void ParseDeclarationSection(
        List<DelphiNode> declarations,
        bool readBodies,
        bool stopAtImplementation)
    {
        while (!IsEnd())
        {
            if (stopAtImplementation &&
                PeekKeyword("implementation"))
            {
                return;
            }

            if (MatchKeyword("resourcestring"))
            {
                ParseConstSection(declarations, resourceStrings: true);
                continue;
            }

            if (MatchKeyword("const"))
            {
                ParseConstSection(
                    declarations);

                continue;
            }

            if (MatchKeyword("var"))
            {
                ParseVarSection(declarations);
                continue;
            }

            if (MatchKeyword("type"))
            {
                ParseTypeSection(
                    declarations);

                continue;
            }

            if (PeekKeyword("class") &&
                (IsKeywordAt(1, "function") || IsKeywordAt(1, "procedure")))
            {
                Advance();
                DelphiNode classCallable = ParseCallableDeclaration(readBodies);
                if (classCallable is DelphiFunction classFunction)
                    classCallable = classFunction with { IsClassMethod = true };
                declarations.Add(classCallable);
                continue;
            }

            if (PeekKeyword("function") ||
                PeekKeyword("procedure") ||
                PeekKeyword("constructor") ||
                PeekKeyword("destructor"))
            {
                DelphiNode callable =
                    ParseCallableDeclaration(
                        readBodies);

                declarations.Add(
                    callable);

                continue;
            }

            if (MatchKeyword("end"))
            {
                MatchSymbol(".");

                break;
            }

            Advance();
        }
    }

    // ========================================================
    // CALLABLE DECLARATION
    // ========================================================

    private DelphiNode ParseCallableDeclaration(
        bool readBody)
    {
        bool isProcedure =
            PeekKeyword("procedure") ||
            PeekKeyword("constructor") ||
            PeekKeyword("destructor");

        if (!isProcedure &&
            !PeekKeyword("function"))
        {
            throw ParserError(
                "Expected function, procedure, constructor, or destructor.");
        }

        // Delphi method resolution:
        //
        // function A.B = C;
        // procedure A.B = C;
        //
        // Recognize it before ParseFunction(),
        // because it has no normal return-type syntax.

        if (IsMethodResolutionAhead())
        {
            Advance();

            string interfaceMethod =
                ReadQualifiedIdentifier();

            ExpectSymbol("=");

            string implementationMethod =
                ReadQualifiedIdentifier();

            ExpectSymbol(";");

            return new DelphiMethodResolution(
                interfaceMethod,
                implementationMethod);
        }

        bool isConstructor = PeekKeyword("constructor");
        bool isDestructor = PeekKeyword("destructor");
        Advance();

        return ParseFunction(
            isProcedure,
            readBody) with
        {
            IsConstructor = isConstructor,
            IsDestructor = isDestructor
        };
    }

    // ========================================================
    // METHOD RESOLUTION LOOKAHEAD
    // ========================================================

    private bool IsMethodResolutionAhead()
    {
        int position =
            _position + 1;

        if (!IsIdentifierAt(position))
        {
            return false;
        }

        position++;

        while (position + 1 < _tokens.Count &&
               IsSymbolAt(position, ".") &&
               IsIdentifierAt(position + 1))
        {
            position += 2;
        }

        return IsSymbolAt(
            position,
            "=");
    }

    private bool IsKeywordAt(
        int offset)
    {
        int position =
            _position + offset;

        if (position < 0 ||
            position >= _tokens.Count)
        {
            return false;
        }

        return _tokens[position].Kind ==
               TokenKind.Keyword;
    }

    private bool IsKeywordAt(
        int offset,
        string keyword)
    {
        int position =
            _position + offset;

        if (position < 0 ||
            position >= _tokens.Count)
        {
            return false;
        }

        return _tokens[position].Kind ==
                   TokenKind.Keyword &&
               _tokens[position].Text.Equals(
                   keyword,
                   StringComparison.OrdinalIgnoreCase);
    }

    private bool IsIdentifierAt(
        int position)
    {
        if (position < 0 ||
            position >= _tokens.Count)
        {
            return false;
        }

        return _tokens[position].Kind ==
                   TokenKind.Identifier ||
               _tokens[position].Kind ==
                   TokenKind.Keyword;
    }

    private bool IsSymbolAt(
        int position,
        string symbol)
    {
        if (position < 0 ||
            position >= _tokens.Count)
        {
            return false;
        }

        return _tokens[position].Kind ==
                   TokenKind.Symbol &&
               _tokens[position].Text == symbol;
    }

    // ========================================================
    // USES
    // ========================================================

    private List<string> ParseUses()
    {
        var result =
            new List<string>();

        if (!MatchKeyword("uses"))
        {
            return result;
        }

        while (!IsEnd())
        {
            if (IsDirective())
            {
                Advance();
                continue;
            }

            if (MatchSymbol(";"))
            {
                break;
            }

            if (MatchSymbol(","))
            {
                continue;
            }

            result.Add(
                ReadQualifiedIdentifier());
        }

        return result;
    }

    // ========================================================
    // CONST
    // ========================================================

    private void ParseConstSection(
        List<DelphiNode> declarations, bool resourceStrings = false)
    {
        while (!IsEnd())
        {
            if (PeekKeyword("const") || PeekKeyword("resourcestring") || PeekKeyword("type") ||
                PeekKeyword("var") ||
                PeekKeyword("function") ||
                PeekKeyword("procedure") ||
                PeekKeyword("constructor") ||
                PeekKeyword("destructor") ||
                PeekKeyword("implementation"))
            {
                return;
            }

            if (!IsIdentifier())
            {
                Advance();
                continue;
            }

            string name =
                ExpectIdentifier();

            string type = "";

            if (MatchSymbol(":"))
            {
                type =
                    ReadTypeExpression();
            }

            if (!MatchSymbol("="))
            {
                continue;
            }

            string value =
                ReadUntilStatementTerminator();

if (string.IsNullOrWhiteSpace(type))
{
    type =
        InferConstantType(value);
}

            declarations.Add(
                new DelphiConst(
                    name,
                    resourceStrings ? "String" : type,
                    value) { IsResourceString = resourceStrings });

            MatchSymbol(";");
        }
    }

    private void ParseVarSection(
        List<DelphiNode> declarations)
    {
        while (!IsEnd())
        {
            if (PeekKeyword("resourcestring") || PeekKeyword("const") ||
                PeekKeyword("type") ||
                PeekKeyword("function") ||
                PeekKeyword("procedure") ||
                PeekKeyword("constructor") ||
                PeekKeyword("destructor") ||
                PeekKeyword("implementation") ||
                PeekKeyword("begin"))
            {
                return;
            }

            if (!IsIdentifier())
            {
                Advance();
                continue;
            }

            var names =
                new List<string>();

            names.Add(
                ExpectIdentifier());

            while (MatchSymbol(","))
            {
                names.Add(
                    ExpectIdentifier());
            }

            string type = "";
            DelphiProcedureType? procedureType = null;

            if (MatchSymbol(":"))
            {
                if (MatchKeyword("function"))
                {
                    procedureType = ParseProcedureType(names[0], isProcedure: false);
                    type = "function";
                }
                else if (MatchKeyword("procedure"))
                {
                    procedureType = ParseProcedureType(names[0], isProcedure: true);
                    type = "procedure";
                }
                else
                {
                    type = ReadTypeExpression();
                    MatchSymbol(";");
                }
            }
            else
            {
                continue;
            }

            foreach (string name in names)
            {
                declarations.Add(
                    new DelphiVariable(
                        name,
                        type,
                        procedureType is null
                            ? null
                            : procedureType with { Name = name }));
            }
        }
    }

    // ========================================================
    // TYPE
    // ========================================================

    private void ParseTypeSection(
        List<DelphiNode> declarations)
    {
        while (!IsEnd())
        {
            if (PeekKeyword("resourcestring") || PeekKeyword("const") ||
                PeekKeyword("var") ||
                PeekKeyword("function") ||
                PeekKeyword("procedure") ||
                PeekKeyword("constructor") ||
                PeekKeyword("destructor") ||
                PeekKeyword("implementation"))
            {
                return;
            }

            if (!IsIdentifier())
            {
                Advance();
                continue;
            }

            string name =
                ExpectIdentifier();

            if (!MatchSymbol("="))
            {
                continue;
            }

            // ------------------------------------------------
            // ENUM
            // ------------------------------------------------

            if (MatchSymbol("("))
            {
                var values =
                    new List<string>();

                while (!IsEnd() &&
                       !PeekSymbol(")"))
                {
                    if (IsIdentifier())
                    {
                        values.Add(
                            ExpectIdentifier());
                    }
                    else
                    {
                        Advance();
                    }

                    MatchSymbol(",");
                }

                ExpectSymbol(")");

                MatchSymbol(";");

                declarations.Add(
                    new DelphiType(
                        name,
                        DelphiTypeKind.Enum,
                        string.Join(
                            ", ",
                            values)));

                continue;
            }

            // ------------------------------------------------
            // POINTER
            // ------------------------------------------------

            if (MatchSymbol("^"))
            {
                string target =
                    ExpectTypeName();

                MatchSymbol(";");

                declarations.Add(
                    new DelphiType(
                        name,
                        DelphiTypeKind.Pointer,
                        target));

                continue;
            }

            // ------------------------------------------------
            // ARRAY
            // ------------------------------------------------

            if (MatchKeyword("array"))
            {
                var definition =
                    new List<string>();

                definition.Add("array");

                if (MatchSymbol("["))
                {
                    definition.Add("[");

                    while (!IsEnd() &&
                           !PeekSymbol("]"))
                    {
                        definition.Add(
                            Current().Text);

                        Advance();
                    }

                    ExpectSymbol("]");

                    definition.Add("]");
                }

                if (MatchKeyword("of"))
                {
                    definition.Add("of");

                    definition.Add(
                        ExpectTypeName());
                }

                MatchSymbol(";");

                declarations.Add(
                    new DelphiType(
                        name,
                        DelphiTypeKind.Array,
                        string.Join(
                            " ",
                            definition)));

                continue;
            }

            // ------------------------------------------------
            // SET
            // ------------------------------------------------

            if (MatchKeyword("set"))
            {
                MatchKeyword("of");

                string elementType =
                    ExpectTypeName();

                MatchSymbol(";");

                declarations.Add(
                    new DelphiType(
                        name,
                        DelphiTypeKind.Set,
                        $"set of {elementType}"));

                continue;
            }

            // ------------------------------------------------
            // FUNCTION TYPE
            // ------------------------------------------------

if (MatchKeyword("function"))
{
    declarations.Add(
        ParseProcedureType(
            name,
            isProcedure: false));

    continue;
}

            // ------------------------------------------------
            // CLASS REFERENCE
            // ------------------------------------------------
            if (IsKeywordAt(0, "class") &&
                IsKeywordAt(1, "of"))
            {
                Advance(); // class
                Advance(); // of

                string target =
                    ExpectTypeName();

                MatchSymbol(";");

                declarations.Add(
                    new DelphiType(
                        name,
                        DelphiTypeKind.ClassReference,
                        target));

                continue;
            }

// ------------------------------------------------
// INTERFACE
// ------------------------------------------------

if (MatchKeyword("interface"))
{
    // A forward declaration ends here; it has no member body.
    if (MatchSymbol(";"))
    {
        declarations.Add(
            new DelphiInterface(
                name,
                null,
                Array.Empty<DelphiClassMember>(),
                IsForward: true));

        continue;
    }

    string? baseType = null;

    if (MatchSymbol("("))
    {
        baseType =
            ReadQualifiedIdentifier();

        ExpectSymbol(")");
    }

    Guid? interfaceId = null;
    if (MatchSymbol("["))
    {
        if (Guid.TryParse(Current().Text.Trim('\''), out var id)) interfaceId = id;
        while (!IsEnd() && !PeekSymbol("]")) Advance();
        MatchSymbol("]");
    }

    var members =
        new List<DelphiClassMember>();

    var visibility =
        DelphiVisibility.Public;

    while (!IsEnd())
    {
        // --------------------------------------------
        // END OF INTERFACE
        // --------------------------------------------

        if (PeekKeyword("end"))
        {
            Advance();

            MatchSymbol(";");

            break;
        }

        // --------------------------------------------
        // VISIBILITY
        // --------------------------------------------

        if (MatchKeyword("private"))
        {
            visibility =
                DelphiVisibility.Private;

            continue;
        }

        if (MatchKeyword("protected"))
        {
            visibility =
                DelphiVisibility.Protected;

            continue;
        }

        if (MatchKeyword("public"))
        {
            visibility =
                DelphiVisibility.Public;

            continue;
        }

        if (MatchKeyword("published"))
        {
            visibility =
                DelphiVisibility.Published;

            continue;
        }

        if (MatchKeyword("automated"))
        {
            visibility =
                DelphiVisibility.Automated;

            continue;
        }

        // --------------------------------------------
        // PROPERTY
        // --------------------------------------------

        if (MatchKeyword("property"))
        {
            var propertyNode =
                ParseProperty();

            members.Add(
                new DelphiClassMember(
                    visibility,
                    DelphiClassMemberKind.Property,
                    propertyNode));

            continue;
        }

        // --------------------------------------------
        // METHOD
        // --------------------------------------------

        if (PeekKeyword("function") ||
            PeekKeyword("procedure"))
        {
            bool isProcedure =
                PeekKeyword("procedure");

            Advance();

            var method =
                ParseFunction(
                    isProcedure,
                    readBody: false);

            members.Add(
                new DelphiClassMember(
                    visibility,
                    DelphiClassMemberKind.Method,
                    method));

            continue;
        }

        Advance();
    }

    declarations.Add(
        new DelphiInterface(
            name,
            baseType,
            members) { InterfaceId = interfaceId });

    continue;
}

            // ------------------------------------------------
            // CLASS / OBJECT
            // ------------------------------------------------

            if (MatchKeyword("class") ||
                MatchKeyword("object"))
            {
                string? baseType = null;
                var ancestorTypes = new List<string>();

                if (MatchSymbol("("))
                {
                    baseType =
                        ReadQualifiedIdentifier();
                    ancestorTypes.Add(baseType);

                    while (MatchSymbol(","))
                    {
                        ancestorTypes.Add(ReadQualifiedIdentifier());
                    }

                    ExpectSymbol(")");
                }

                // Forward declaration:
                //
                // TFoo = class;

                if (MatchSymbol(";"))
                {
                    declarations.Add(
                        new DelphiClass(
                            name,
                            baseType,
                            new List<DelphiClassMember>())
                        {
                            AncestorTypes = ancestorTypes
                        });

                    continue;
                }

                var members =
                    new List<DelphiClassMember>();

                var visibility =
                    DelphiVisibility.Public;

                while (!IsEnd())
                {
                    // ----------------------------------------
                    // END OF CLASS
                    // ----------------------------------------

                    if (PeekKeyword("end"))
                    {
                        Advance();

                        MatchSymbol(";");

                        break;
                    }

                    // ----------------------------------------
                    // VISIBILITY
                    // ----------------------------------------

                    if (MatchKeyword("private"))
                    {
                        visibility =
                            DelphiVisibility.Private;

                        continue;
                    }

                    if (MatchKeyword("protected"))
                    {
                        visibility =
                            DelphiVisibility.Protected;

                        continue;
                    }

                    if (MatchKeyword("public"))
                    {
                        visibility =
                            DelphiVisibility.Public;

                        continue;
                    }

                    if (MatchKeyword("published"))
                    {
                        visibility =
                            DelphiVisibility.Published;

                        continue;
                    }

                    if (MatchKeyword("automated"))
                    {
                        visibility =
                            DelphiVisibility.Automated;

                        continue;
                    }

                    // ----------------------------------------
                    // PROPERTY
                    // ----------------------------------------

                    if (MatchKeyword("property"))
                    {
                        var property =
                            ParseProperty();

                        members.Add(
                            new DelphiClassMember(
                                visibility,
                                DelphiClassMemberKind.Property,
                                property));

                        continue;
                    }

                    // ----------------------------------------
                    // CLASS FUNCTION / PROCEDURE
                    // ----------------------------------------

                    if (PeekKeyword("class") &&
                        (IsKeywordAt(
                             1,
                             "function") ||
                         IsKeywordAt(
                             1,
                             "procedure")))
                    {
                        Advance();

                        bool isProcedure =
                            PeekKeyword("procedure");

                        Advance();

                        var classFunction =
                            ParseFunction(
                                isProcedure,
                                readBody: false) with { IsClassMethod = true };

                        members.Add(
                            new DelphiClassMember(
                                visibility,
                                DelphiClassMemberKind.Method,
                                classFunction));

                        continue;
                    }

                    // ----------------------------------------
                    // FUNCTION / PROCEDURE
                    // ----------------------------------------

                    if (PeekKeyword("function") ||
                        PeekKeyword("procedure"))
                    {
                        bool isProcedure =
                            PeekKeyword("procedure");

                        // Class method resolution:
                        //
                        // function IFoo.GetByID = GetPicture;
                        //
                        // Keep this before ordinary
                        // ParseFunction().

                        if (IsMethodResolutionAhead())
                        {
                            Advance();

                            string interfaceMethod =
                                ReadQualifiedIdentifier();

                            ExpectSymbol("=");

                            string implementationMethod =
                                ReadQualifiedIdentifier();

                            ExpectSymbol(";");

                            members.Add(
                                new DelphiClassMember(
                                    visibility,
                                    DelphiClassMemberKind.MethodResolution,
                                    new DelphiMethodResolution(
                                        interfaceMethod,
                                        implementationMethod)));

                            continue;
                        }

                        Advance();

                        var classFunction =
                            ParseFunction(
                                isProcedure,
                                readBody: false);

                        members.Add(
                            new DelphiClassMember(
                                visibility,
                                DelphiClassMemberKind.Method,
                                classFunction));

                        continue;
                    }

                    // ----------------------------------------
                    // CONSTRUCTOR
                    // ----------------------------------------

                    if (MatchKeyword("constructor"))
                    {
                        var constructor =
                            ParseFunction(
                                isProcedure: true,
                                readBody: false) with { IsConstructor = true };

                        members.Add(
                            new DelphiClassMember(
                                visibility,
                                DelphiClassMemberKind.Method,
                                constructor));

                        continue;
                    }

                    // ----------------------------------------
                    // DESTRUCTOR
                    // ----------------------------------------

                    if (MatchKeyword("destructor"))
                    {
                        var destructor =
                            ParseFunction(
                                isProcedure: true,
                                readBody: false) with { IsDestructor = true };

                        members.Add(
                            new DelphiClassMember(
                                visibility,
                                DelphiClassMemberKind.Method,
                                destructor));

                        continue;
                    }

                    // ----------------------------------------
                    // FIELD
                    // ----------------------------------------

                    if (IsIdentifier())
                    {
                        var fieldNames = new List<string> { ExpectIdentifier() };
                        while (MatchSymbol(","))
                            fieldNames.Add(ExpectIdentifier());

                        if (MatchSymbol(":"))
                        {
                            string fieldType = ReadTypeExpression();
                            MatchSymbol(";");

                            foreach (string fieldName in fieldNames)
                                members.Add(new DelphiClassMember(visibility,
                                    DelphiClassMemberKind.Field, new DelphiField(fieldName, fieldType)));

                            continue;
                        }
                    }

                    Advance();
                }

                declarations.Add(
                    new DelphiClass(
                        name,
                        baseType,
                        members)
                    {
                        AncestorTypes = ancestorTypes
                    });

                continue;
            }

// ------------------------------------------------
// PACKED
// ------------------------------------------------

bool packedRecord = MatchKeyword("packed");

            // ------------------------------------------------
            // RECORD
            // ------------------------------------------------

if (MatchKeyword("record"))
{
    var definition =
        new List<string>();

    var fields =
        new List<DelphiField>();

    DelphiVariantPart? variantPart = null;
    int depth = 1;

    while (!IsEnd() &&
           depth > 0)
    {
        if (PeekKeyword("record"))
        {
            depth++;
        }
        else if (PeekKeyword("end"))
        {
            depth--;

            if (depth == 0)
            {
                Advance();
                break;
            }
        }

        if (depth == 0)
            break;

        if (PeekKeyword("case"))
        {
            Advance();

            variantPart =
                ParseVariantRecordPart(
                    out string variantDefinition);

            definition.Add(variantDefinition);
            continue;
        }

        if (IsIdentifier())
        {
            var fieldNames =
                new List<string>
                {
                    ExpectIdentifier()
                };

            while (MatchSymbol(","))
            {
                fieldNames.Add(
                    ExpectIdentifier());
            }

            if (MatchSymbol(":"))
            {
                string fieldType =
                    ReadTypeExpression(stopAtRecordEnd: true);

                MatchSymbol(";");

                foreach (string fieldName in fieldNames)
                {
                    fields.Add(
                        new DelphiField(
                            fieldName,
                            fieldType));

                    definition.Add(
                        $"{fieldName} : {fieldType} ;");
                }

                continue;
            }

            definition.AddRange(fieldNames);
            continue;
        }

        definition.Add(
            Current().Text);

        Advance();
    }

    MatchSymbol(";");

    declarations.Add(
        new DelphiType(
            name,
            DelphiTypeKind.Record,
            string.Join(
                " ",
                definition),
            fields,
            variantPart) { IsPacked = packedRecord });

    continue;
}

            // ------------------------------------------------
            // PROCEDURE TYPE
            // ------------------------------------------------

if (MatchKeyword("procedure"))
{
    declarations.Add(
        ParseProcedureType(
            name,
            isProcedure: true));

    continue;
}

            // ------------------------------------------------
            // FUNCTION TYPE
            // ------------------------------------------------

if (MatchKeyword("function"))
{
    declarations.Add(
        ParseProcedureType(
            name,
            isProcedure: false));

    continue;
}

// ------------------------------------------------
// SIMPLE / UNKNOWN TYPE
// ------------------------------------------------

var simpleTypeTokens =
    new List<string>();

while (!IsEnd() &&
       !PeekSymbol(";"))
{
    simpleTypeTokens.Add(
        Current().Text);

    Advance();
}

MatchSymbol(";");

string simpleTypeDefinition =
    string.Join(
        " ",
        simpleTypeTokens);

DelphiTypeKind simpleTypeKind =
    (simpleTypeTokens.Count == 1 &&
     System.Text.RegularExpressions.Regex.IsMatch(
         simpleTypeTokens[0], @"^[\p{L}_][\p{L}\p{Nd}_]*$")) ||
    IsQualifiedTypeName(simpleTypeTokens)
        ? DelphiTypeKind.Simple
        : DelphiTypeKind.Unknown;

declarations.Add(
    new DelphiType(
        name,
        simpleTypeKind,
        simpleTypeDefinition));
        }
    }

private DelphiVariantPart ParseVariantRecordPart(
    out string definition)
{
    var tagTokens = new List<string>();

    while (!IsEnd() &&
           !PeekKeyword("of"))
    {
        tagTokens.Add(Current().Text);
        Advance();
    }

    if (tagTokens.Count == 0)
    {
        throw ParserError(
            "Expected variant-record tag type before 'of'.");
    }

    string? tagFieldName = null;
    int colonIndex = tagTokens.IndexOf(":");
    string tagType;

    if (colonIndex >= 0)
    {
        tagFieldName = string.Join(
            " ",
            tagTokens.Take(colonIndex));

        tagType = string.Join(
            " ",
            tagTokens.Skip(colonIndex + 1));
    }
    else
    {
        tagType = string.Join(" ", tagTokens);
    }

    if (string.IsNullOrWhiteSpace(tagType))
    {
        throw ParserError(
            "Expected variant-record tag type.");
    }

    ExpectKeyword("of");

    var variants = new List<DelphiVariant>();
    var definitionParts = new List<string>
    {
        "case",
        string.Join(" ", tagTokens),
        "of"
    };

    while (!IsEnd() &&
           !PeekKeyword("end"))
    {
        var labelTokens = new List<string>();

        while (!IsEnd() &&
               !PeekSymbol(":"))
        {
            labelTokens.Add(Current().Text);
            Advance();
        }

        if (labelTokens.Count == 0)
        {
            throw ParserError(
                "Expected variant label before ':'.");
        }

        ExpectSymbol(":");
        ExpectSymbol("(");

        var variantFields =
            ParseVariantRecordFields();

        ExpectSymbol(")");
        MatchSymbol(";");

        var labels = string.Join(
                "",
                labelTokens)
            .Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries)
            .ToList();

        if (labels.Count == 0)
        {
            throw ParserError(
                "Expected at least one variant label.");
        }

        variants.Add(
            new DelphiVariant(
                labels,
                variantFields));

        definitionParts.Add(
            string.Join(
                " ",
                labelTokens) +
            " : ( " +
            string.Join(
                " ",
                variantFields.Select(
                    field => $"{field.Name} : {field.Type} ;")) +
            " ) ;");
    }

    if (variants.Count == 0)
    {
        throw ParserError(
            "Expected at least one variant-record alternative.");
    }

    definition = string.Join(" ", definitionParts);

    return new DelphiVariantPart(
        tagFieldName,
        tagType,
        variants);
}

private List<DelphiField> ParseVariantRecordFields()
{
    var fields = new List<DelphiField>();

    while (!IsEnd() &&
           !PeekSymbol(")"))
    {
        var names = new List<string>();

        if (!IsIdentifier())
        {
            throw ParserError(
                "Expected variant-record field name.");
        }

        names.Add(ExpectIdentifier());

        while (MatchSymbol(","))
        {
            names.Add(ExpectIdentifier());
        }

        ExpectSymbol(":");

        var typeParts = new List<string>();
        int squareDepth = 0;
        int roundDepth = 0;

        while (!IsEnd())
        {
            if (PeekSymbol("["))
            {
                squareDepth++;
            }
            else if (PeekSymbol("]") && squareDepth > 0)
            {
                squareDepth--;
            }
            else if (PeekSymbol("("))
            {
                roundDepth++;
            }
            else if (PeekSymbol(")") && roundDepth > 0)
            {
                roundDepth--;
            }

            if (squareDepth == 0 &&
                roundDepth == 0 &&
                (PeekSymbol(";") || PeekSymbol(")")))
            {
                break;
            }

            typeParts.Add(Current().Text);
            Advance();
        }

        string fieldType = string.Join(" ", typeParts);

        if (string.IsNullOrWhiteSpace(fieldType))
        {
            throw ParserError(
                "Expected variant-record field type.");
        }

        foreach (string fieldName in names)
        {
            fields.Add(
                new DelphiField(
                    fieldName,
                    fieldType));
        }

        if (MatchSymbol(";"))
        {
            if (PeekSymbol(")"))
            {
                break;
            }

            continue;
        }

        break;
    }

    return fields;
}

private static bool IsQualifiedTypeName(
    IReadOnlyList<string> tokens)
{
    return tokens.Count == 3 &&
           !string.IsNullOrWhiteSpace(tokens[0]) &&
           tokens[1] == "." &&
           !string.IsNullOrWhiteSpace(tokens[2]);
}

private static bool IsSimpleTypeName(
    string typeName)
{
    return typeName.Equals(
               "Integer",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "Boolean",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "String",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "Real",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "Double",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "Single",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "Char",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "Byte",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "Word",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "Cardinal",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "Int64",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "LongInt",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "ShortInt",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "LongWord",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "LongBool",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "WideChar",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "WideString",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "PWideChar",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "PChar",
               StringComparison.OrdinalIgnoreCase) ||
           typeName.Equals(
               "DWORD",
               StringComparison.OrdinalIgnoreCase);
}

private static string InferConstantType(
    string value)
{
    string text = value.Trim();

    // The parser joins tokens with spaces, including a unary sign.
    text = System.Text.RegularExpressions.Regex.Replace(
        text, @"^([+-])\s+(?=\d)", "$1");

    if (text.Equals(
            "true",
            StringComparison.OrdinalIgnoreCase) ||
        text.Equals(
            "false",
            StringComparison.OrdinalIgnoreCase))
    {
        return "Boolean";
    }

    if (text.StartsWith("'") &&
        text.EndsWith("'") &&
        text.Length >= 2)
    {
        return text.Length == 3
            ? "Char"
            : "String";
    }

    if (text.StartsWith("$", StringComparison.Ordinal) &&
        text.Length > 1 &&
        text[1..].All(Uri.IsHexDigit))
    {
        if (ulong.TryParse(
            text[1..],
            System.Globalization.NumberStyles.AllowHexSpecifier,
            System.Globalization.CultureInfo.InvariantCulture,
            out ulong hexadecimal))
        {
            if (hexadecimal <= int.MaxValue)
                return "Integer";

            if (hexadecimal <= uint.MaxValue)
                return "Cardinal";

            return hexadecimal <= long.MaxValue ? "Int64" : "UInt64";
        }

        return "";
    }

    if (int.TryParse(
            text,
            System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture,
            out _))
    {
        return "Integer";
    }

    if (long.TryParse(text, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out _))
        return "Int64";

    if (double.TryParse(
            text,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out _))
    {
        return "Real";
    }

    if (text.StartsWith("#", StringComparison.Ordinal))
    {
        int codeCount = System.Text.RegularExpressions.Regex.Matches(text, @"#\d+").Count;
        if (codeCount > 0 &&
            System.Text.RegularExpressions.Regex.Replace(text, @"#\d+", "").Length == 0)
        {
            return codeCount == 1 ? "Char" : "String";
        }
    }

    if (text.StartsWith("[", StringComparison.Ordinal) &&
        text.EndsWith("]", StringComparison.Ordinal))
    {
        var setTokens = new FireURQ.Porter.Lexer.DelphiLexer(text).Tokenize();

        bool hasCharacterLiteral = setTokens.Any(token =>
            token.Kind == FireURQ.Porter.Lexer.TokenKind.Character ||
            (token.Kind == FireURQ.Porter.Lexer.TokenKind.String &&
             token.Text.Length >= 2 &&
             token.Text[1..^1].Replace("''", "'").Length == 1));

        return hasCharacterLiteral ? "set of Char" : "set of Byte";
    }

    return "";
}

    // ========================================================
    // PROPERTY
    // ========================================================

    private DelphiProperty ParseProperty()
    {
        string name =
            ExpectIdentifier();

        var parameters =
            new List<DelphiParameter>();

        if (MatchSymbol("["))
        {
            while (!IsEnd() &&
                   !PeekSymbol("]"))
            {
                var parameterKind =
                    DelphiParameterKind.Value;

                if (MatchKeyword("const"))
                {
                    parameterKind =
                        DelphiParameterKind.Const;
                }
                else if (MatchKeyword("var"))
                {
                    parameterKind =
                        DelphiParameterKind.Var;
                }
                else if (MatchKeyword("out"))
                {
                    parameterKind =
                        DelphiParameterKind.Out;
                }

                var parameterNames =
                    new List<string>();

                parameterNames.Add(
                    ExpectIdentifier());

                while (MatchSymbol(","))
                {
                    parameterNames.Add(
                        ExpectIdentifier());
                }

                string parameterType = "";

                if (MatchSymbol(":"))
                {
                    parameterType =
                        ReadParameterType();
                }

                foreach (var parameterName in parameterNames)
                {
                    parameters.Add(
                        new DelphiParameter(
                            parameterName,
                            parameterType,
                            parameterKind,
                            null));
                }

                MatchSymbol(";");
            }

            ExpectSymbol("]");
        }

        string type = "";

        if (MatchSymbol(":"))
        {
            type =
                ReadPropertyType();
        }

        string? readAccessor = null;
        string? writeAccessor = null;

        bool isDefault = false;

        while (!IsEnd() &&
               !PeekSymbol(";"))
        {
            if (MatchKeyword("read"))
            {
                readAccessor =
                    ReadQualifiedIdentifier();

                continue;
            }

            if (MatchKeyword("write"))
            {
                writeAccessor =
                    ReadQualifiedIdentifier();

                continue;
            }

            if (MatchKeyword("default"))
            {
                isDefault = true;

                continue;
            }

            Advance();
        }

        MatchSymbol(";");

        // Delphi permits a default-property directive
        // after the property declaration terminator.
        if (MatchKeyword("default"))
        {
            isDefault = true;
            MatchSymbol(";");
        }

        return new DelphiProperty(
            name,
            type,
            parameters,
            readAccessor,
            writeAccessor,
            isDefault);
    }

    private DelphiFunction ParseFunction(
        bool isProcedure,
        bool readBody)
    {
        string name =
            ReadQualifiedIdentifier();

        var parameters =
            new List<DelphiParameter>();

        if (MatchSymbol("("))
        {
            while (!IsEnd() &&
                   !PeekSymbol(")"))
            {
                var parameterKind =
                    DelphiParameterKind.Value;

                if (MatchKeyword("const"))
                {
                    parameterKind =
                        DelphiParameterKind.Const;
                }
                else if (MatchKeyword("var"))
                {
                    parameterKind =
                        DelphiParameterKind.Var;
                }
                else if (MatchKeyword("out"))
                {
                    parameterKind =
                        DelphiParameterKind.Out;
                }

                var parameterNames =
                    new List<string>();

                parameterNames.Add(
                    ExpectIdentifier());

                while (MatchSymbol(","))
                {
                    parameterNames.Add(
                        ExpectIdentifier());
                }

                string parameterType = "";

                if (MatchSymbol(":"))
                {
                    parameterType =
                        ReadParameterType();
                }

                string? defaultValue = null;

                if (MatchSymbol("="))
                {
                    defaultValue =
                        ReadParameterDefaultValue();
                }

                foreach (string parameterName in parameterNames)
                {
                    parameters.Add(
                        new DelphiParameter(
                            parameterName,
                            parameterType,
                            parameterKind,
                            defaultValue));
                }

                MatchSymbol(";");
            }

            ExpectSymbol(")");
        }

        string returnType = "";

        if (!isProcedure)
        {
            ExpectSymbol(":");

            returnType =
                ExpectTypeName();
        }

        MatchSymbol(";");

var modifiers = new List<string>();
while (!IsEnd())
{
    if (IsDirective())
    {
        Advance();
        continue;
    }

    string modifier = Current().Text.ToLowerInvariant();
    if (Current().Kind is not (TokenKind.Keyword or TokenKind.Identifier) ||
        modifier is not (
            "virtual" or "dynamic" or "override" or "abstract" or
            "reintroduce" or "overload" or "inline" or "static" or
            "stdcall" or "cdecl" or "register" or "pascal" or "safecall"))
        break;

    modifiers.Add(modifier);
    Advance();
    MatchSymbol(";");
}

IReadOnlyList<DelphiVariable> localVariables =
    Array.Empty<DelphiVariable>();

IReadOnlyList<LexerToken> bodyTokens =
    Array.Empty<LexerToken>();

var localFunctions = new List<DelphiFunction>();
var localConstants = new List<DelphiConst>();
if (readBody)
{
    localVariables =
        ParseLocalDeclarations(localFunctions, localConstants);

    bodyTokens =
        ReadFunctionBody();
}

return new DelphiFunction(
    name,
    parameters,
    returnType,
    isProcedure,
    localVariables,
    bodyTokens)
{
    Modifiers = modifiers,
    LocalConstants = localConstants.ToArray(),
    LocalFunctions = localFunctions.ToArray()
};
    }

    // ========================================================
    // LOCAL DECLARATIONS
    // ========================================================

private IReadOnlyList<DelphiVariable> ParseLocalDeclarations(
    List<DelphiFunction> localFunctions, List<DelphiConst> localConstants)
{
    var variables =
        new List<DelphiVariable>();

    while (!IsEnd())
    {
        if (PeekKeyword("var"))
        {
            Advance();

            ParseLocalVariableSection(
                variables);

            continue;
        }

        if (MatchKeyword("const"))
        {
            while (_position + 1 < _tokens.Count && IsIdentifier() &&
                   _tokens[_position + 1].Text is "=" or ":")
            {
                string name = ExpectIdentifier();
                bool untyped = MatchSymbol("=");
                int first = _position;
                string value = ReadUntilStatementTerminator();
                int count = _position - first;
                MatchSymbol(";");
                // Typed constants may hold writable static storage in Delphi.
                if (!untyped || count != 1)
                    continue;
                var token = _tokens[first];
                if (token.Kind is not (TokenKind.String or TokenKind.Number) &&
                    !value.Equals("true", StringComparison.OrdinalIgnoreCase) &&
                    !value.Equals("false", StringComparison.OrdinalIgnoreCase))
                    continue;
                var type = InferConstantType(value);
                if (type != "")
                    localConstants.Add(new DelphiConst(name, type, value));
            }
            continue;
        }

        if (PeekKeyword("type"))
        {
            Advance();
            SkipLocalDeclarationSection();

            continue;
        }

        if (PeekKeyword("function") ||
            PeekKeyword("procedure"))
        {
            bool isProcedure = PeekKeyword("procedure");
            Advance();
            localFunctions.Add(ParseFunction(isProcedure, readBody: true));

            continue;
        }

        break;
    }

    return variables;
}

private void ParseLocalVariableSection(
    List<DelphiVariable> variables)
{
    while (!IsEnd())
    {
        if (PeekKeyword("const") ||
            PeekKeyword("type") ||
            PeekKeyword("function") ||
            PeekKeyword("procedure") ||
            PeekKeyword("begin"))
        {
            return;
        }

        if (!IsIdentifier())
        {
            Advance();
            continue;
        }

        var names = new List<string> { ExpectIdentifier() };
        while (MatchSymbol(","))
            names.Add(ExpectIdentifier());

        if (!MatchSymbol(":"))
            continue;

        string type = ReadTypeExpression();

        string? absoluteTarget = null;
        var absolute = System.Text.RegularExpressions.Regex.Match(
            type,
            @"^(?<type>.+?)\s+absolute\s+(?<target>[\p{L}_][\p{L}\p{Nd}_]*)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        if (absolute.Success)
        {
            type = absolute.Groups["type"].Value.Trim();
            absoluteTarget = absolute.Groups["target"].Value;
        }

        foreach (string name in names)
        {
            variables.Add(
                new DelphiVariable(
                    name,
                    type,
                    AbsoluteTarget: absoluteTarget));
        }

        MatchSymbol(";");
    }
}

    private void SkipLocalDeclarationSection()
    {
        while (!IsEnd() &&
               !PeekKeyword("var") &&
               !PeekKeyword("const") &&
               !PeekKeyword("begin") &&
               !PeekKeyword("function") &&
               !PeekKeyword("procedure"))
        {
            Advance();
        }
    }

    // ========================================================
    // FUNCTION BODY
    // ========================================================

    private IReadOnlyList<LexerToken> ReadFunctionBody()
    {
        var body = new List<LexerToken>();

        if (!PeekKeyword("begin"))
            return body;

        int blockDepth = 0;

        while (!IsEnd())
        {
            if (IsDirective())
            {
                Advance();
                continue;
            }

            if (PeekKeyword("begin") ||
                PeekKeyword("case") ||
                PeekKeyword("try"))
            {
                blockDepth++;
            }
            else if (PeekKeyword("end"))
            {
                body.Add(Current());
                Advance();
                blockDepth--;

                if (blockDepth == 0)
                {
                    MatchSymbol(";");
                    break;
                }

                continue;
            }

            body.Add(Current());
            Advance();
        }

        return body;
    }

    // ========================================================
    // TYPE HELPERS
    // ========================================================

    private string ReadPropertyType()
    {
        var parts =
            new List<string>();

        while (!IsEnd())
        {
            if (PeekKeyword("read") ||
                PeekKeyword("write") ||
                PeekKeyword("default") ||
                PeekSymbol(";"))
            {
                break;
            }

            parts.Add(
                Current().Text);

            Advance();
        }

        return string.Join(
            " ",
            parts);
    }

    private string ReadParameterType()
    {
        var parts =
            new List<string>();

        while (!IsEnd())
        {
            if (PeekSymbol("=") ||
                PeekSymbol(";") ||
                PeekSymbol(")") ||
                PeekSymbol("]") ||
                PeekSymbol(","))
            {
                break;
            }

            parts.Add(
                Current().Text);

            Advance();
        }

        return string.Join(
            " ",
            parts);
    }

    private string ReadTypeExpression(bool stopAtRecordEnd = false)
    {
        var parts =
            new List<string>();

        while (!IsEnd())
        {
            if (PeekSymbol("=") ||
                PeekSymbol(";") ||
                (stopAtRecordEnd && PeekKeyword("end")))
            {
                break;
            }

            parts.Add(
                Current().Text);

            Advance();
        }

        return string.Join(
            " ",
            parts);
    }

    private string ReadParameterDefaultValue()
    {
        var parts =
            new List<string>();

        int roundDepth = 0;
        int squareDepth = 0;
        int curlyDepth = 0;

        while (!IsEnd())
        {
            if (PeekSymbol("("))
            {
                roundDepth++;
            }
            else if (PeekSymbol(")"))
            {
                if (roundDepth == 0 &&
                    squareDepth == 0 &&
                    curlyDepth == 0)
                {
                    break;
                }

                if (roundDepth > 0)
                {
                    roundDepth--;
                }
            }
            else if (PeekSymbol("["))
            {
                squareDepth++;
            }
            else if (PeekSymbol("]"))
            {
                if (squareDepth > 0)
                {
                    squareDepth--;
                }
            }
            else if (PeekSymbol("{"))
            {
                curlyDepth++;
            }
            else if (PeekSymbol("}"))
            {
                if (curlyDepth > 0)
                {
                    curlyDepth--;
                }
            }
            else if (PeekSymbol(";") &&
                     roundDepth == 0 &&
                     squareDepth == 0 &&
                     curlyDepth == 0)
            {
                break;
            }

            parts.Add(
                Current().Text);

            Advance();
        }

        return string.Join(
            " ",
            parts);
    }

    private string ExpectTypeName()
    {
        return ReadQualifiedIdentifier();
    }

    // ========================================================
    // IDENTIFIERS
    // ========================================================

    private string ReadQualifiedIdentifier()
    {
        string result =
            ExpectIdentifier();

        while (MatchSymbol("."))
        {
            result += ".";

            result +=
                ExpectIdentifier();
        }

        return result;
    }

    private string ExpectIdentifier()
    {
        if (!IsIdentifier())
        {
            throw ParserError(
                "Expected identifier.");
        }

        string text =
            Current().Text;

        Advance();

        return text;
    }

    // ========================================================
    // TOKEN HELPERS
    // ========================================================

    private string ReadUntil(
        string symbol)
    {
        var parts =
            new List<string>();

        while (!IsEnd() &&
               !PeekSymbol(symbol))
        {
            parts.Add(
                Current().Text);

            Advance();
        }

        return string.Join(
            " ",
            parts);
    }

private string ReadQualifiedTypeExpression()
{
    var parts =
        new List<string>();

    while (!IsEnd())
    {
        if (PeekSymbol(";") ||
            PeekKeyword("of"))
        {
            break;
        }

        parts.Add(
            Current().Text);

        Advance();
    }

    return string.Join(
        " ",
        parts);
}

private static bool IsCallingConvention(
    string text)
{
    return text.Equals(
               "stdcall",
               StringComparison.OrdinalIgnoreCase) ||
           text.Equals(
               "cdecl",
               StringComparison.OrdinalIgnoreCase) ||
           text.Equals(
               "register",
               StringComparison.OrdinalIgnoreCase) ||
           text.Equals(
               "pascal",
               StringComparison.OrdinalIgnoreCase) ||
           text.Equals(
               "safecall",
               StringComparison.OrdinalIgnoreCase) ||
           text.Equals(
               "fastcall",
               StringComparison.OrdinalIgnoreCase);
}

private DelphiProcedureType ParseProcedureType(
    string name,
    bool isProcedure)
{
    var parameters =
        new List<DelphiParameter>();

    // ------------------------------------------------
    // PARAMETERS
    // ------------------------------------------------

    if (MatchSymbol("("))
    {
        while (!IsEnd() &&
               !PeekSymbol(")"))
        {
            DelphiParameterKind parameterKind =
                DelphiParameterKind.Value;

            if (MatchKeyword("const"))
            {
                parameterKind =
                    DelphiParameterKind.Const;
            }
            else if (MatchKeyword("var"))
            {
                parameterKind =
                    DelphiParameterKind.Var;
            }
            else if (MatchKeyword("out"))
            {
                parameterKind =
                    DelphiParameterKind.Out;
            }

            var names =
                new List<string>();

            names.Add(
                ExpectIdentifier());

            while (MatchSymbol(","))
            {
                names.Add(
                    ExpectIdentifier());
            }

            ExpectSymbol(":");

            string type =
                ReadParameterType();

            foreach (string parameterName in names)
            {
                parameters.Add(
                    new DelphiParameter(
                        parameterName,
                        type,
                        parameterKind,
                        null));
            }

            if (!MatchSymbol(";"))
            {
                break;
            }
        }

        ExpectSymbol(")");
    }

    // ------------------------------------------------
    // RETURN TYPE
    // ------------------------------------------------

    string returnType = "";

    if (!isProcedure &&
        MatchSymbol(":"))
    {
        returnType =
            ReadQualifiedTypeExpression();
    }

    // ------------------------------------------------
    // DIRECTIVES
    // ------------------------------------------------

    bool isMethodOfObject = false;
    string? callingConvention = null;

    // Consume only recognized modifiers before the declaration terminator.
    while (!IsEnd() && !PeekSymbol(";"))
    {
        if (PeekKeyword("of"))
        {
            Advance();
            if (MatchKeyword("object"))
                isMethodOfObject = true;
            else
                break;

            continue;
        }

        if (IsCallingConvention(Current().Text))
        {
            callingConvention = Current().Text;
            Advance();
            continue;
        }

        break;
    }

    MatchSymbol(";");

    // A convention may follow the first semicolon. A new declaration may not.
    if (!IsEnd() && IsCallingConvention(Current().Text))
    {
        callingConvention = Current().Text;
        Advance();
        MatchSymbol(";");
    }

    return new DelphiProcedureType(
        name,
        parameters,
        returnType,
        isProcedure,
        isMethodOfObject,
        callingConvention);
}

private string ReadUntilParameterTerminator()
{
    var parts =
        new List<string>();

    int roundDepth = 0;
    int squareDepth = 0;

    while (!IsEnd())
    {
        if (PeekSymbol("("))
        {
            roundDepth++;
        }
        else if (PeekSymbol(")"))
        {
            if (roundDepth == 0)
            {
                break;
            }

            roundDepth--;
        }
        else if (PeekSymbol("["))
        {
            squareDepth++;
        }
        else if (PeekSymbol("]"))
        {
            if (squareDepth > 0)
            {
                squareDepth--;
            }
        }

        if (roundDepth == 0 &&
            squareDepth == 0 &&
            (PeekSymbol(";") ||
             PeekSymbol(")")))
        {
            break;
        }

        parts.Add(
            Current().Text);

        Advance();
    }

    return string.Join(
        " ",
        parts);
}

    private string ReadCallableTypeDefinition()
    {
        var parts =
            new List<string>();

        int parenDepth = 0;

        while (!IsEnd())
        {
            if (PeekSymbol("("))
            {
                parenDepth++;
                parts.Add(Current().Text);
                Advance();
                continue;
            }

            if (PeekSymbol(")"))
            {
                parenDepth--;
                parts.Add(Current().Text);
                Advance();
                continue;
            }

            if (PeekSymbol(";") &&
                parenDepth == 0)
            {
                int nextPosition =
                    _position + 1;

                if (nextPosition >= _tokens.Count)
                {
                    break;
                }

                string nextText =
                    _tokens[nextPosition].Text;

                if (IsCallableDirective(nextText))
                {
                    parts.Add(Current().Text);
                    Advance();
                    continue;
                }

                break;
            }

            parts.Add(Current().Text);
            Advance();
        }

        return string.Join(
            " ",
            parts);
    }

    private bool IsCallableDirective(
        string text)
    {
        return text.Equals(
                   "stdcall",
                   StringComparison.OrdinalIgnoreCase) ||
               text.Equals(
                   "cdecl",
                   StringComparison.OrdinalIgnoreCase) ||
               text.Equals(
                   "register",
                   StringComparison.OrdinalIgnoreCase) ||
               text.Equals(
                   "pascal",
                   StringComparison.OrdinalIgnoreCase) ||
               text.Equals(
                   "safecall",
                   StringComparison.OrdinalIgnoreCase) ||
               text.Equals(
                   "fastcall",
                   StringComparison.OrdinalIgnoreCase);
    }

    private string ReadUntilStatementTerminator()
    {
        var parts =
            new List<string>();

        int roundDepth = 0;
        int squareDepth = 0;
        int curlyDepth = 0;

        while (!IsEnd())
        {
            if (PeekSymbol("("))
            {
                roundDepth++;
            }
            else if (PeekSymbol(")"))
            {
                if (roundDepth > 0)
                {
                    roundDepth--;
                }
            }
            else if (PeekSymbol("["))
            {
                squareDepth++;
            }
            else if (PeekSymbol("]"))
            {
                if (squareDepth > 0)
                {
                    squareDepth--;
                }
            }
            else if (PeekSymbol("{"))
            {
                curlyDepth++;
            }
            else if (PeekSymbol("}"))
            {
                if (curlyDepth > 0)
                {
                    curlyDepth--;
                }
            }
            else if (PeekSymbol(";") &&
                     roundDepth == 0 &&
                     squareDepth == 0 &&
                     curlyDepth == 0)
            {
                break;
            }

            parts.Add(
                Current().Text);

            Advance();
        }

        return string.Join(
            " ",
            parts);
    }

private bool IsDirective()
{
    return Current().Kind == TokenKind.Directive;
}

    private LexerToken Current()
    {
        if (_position >= _tokens.Count)
        {
            return _tokens[^1];
        }

        return _tokens[_position];
    }

    private bool IsEnd()
    {
        return Current().Kind ==
               TokenKind.EndOfFile;
    }

    private bool IsIdentifier()
    {
        return Current().Kind ==
                   TokenKind.Identifier ||
               Current().Kind ==
                   TokenKind.Keyword;
    }

    private bool PeekKeyword(
        string keyword)
    {
        return Current().Kind ==
                   TokenKind.Keyword &&
               Current().Text.Equals(
                   keyword,
                   StringComparison.OrdinalIgnoreCase);
    }

    private bool PeekSymbol(
        string symbol)
    {
        return Current().Kind ==
                   TokenKind.Symbol &&
               Current().Text == symbol;
    }

    private bool MatchKeyword(
        string keyword)
    {
        if (!PeekKeyword(keyword))
        {
            return false;
        }

        Advance();

        return true;
    }

    private bool MatchSymbol(
        string symbol)
    {
        if (!PeekSymbol(symbol))
        {
            return false;
        }

        Advance();

        return true;
    }

    private void ExpectKeyword(
        string keyword)
    {
        if (!MatchKeyword(keyword))
        {
            throw ParserError(
                $"Expected keyword '{keyword}'.");
        }
    }

    private void ExpectSymbol(
        string symbol)
    {
        if (!MatchSymbol(symbol))
        {
            throw ParserError(
                $"Expected symbol '{symbol}'.");
        }
    }

    private void Advance()
    {
        if (_position <
            _tokens.Count - 1)
        {
            _position++;
        }
    }

    // ========================================================
    // ERROR DIAGNOSTICS
    // ========================================================

    private Exception ParserError(
        string message)
    {
        string current =
            IsEnd()
                ? "<EOF>"
                : $"{Current().Kind} '{Current().Text}'";

        var context =
            new List<string>();

        const int radius = 8;

        int start =
            Math.Max(
                0,
                _position - radius);

        int end =
            Math.Min(
                _tokens.Count,
                _position + radius + 1);

        for (int i = start;
             i < end;
             i++)
        {
            var token =
                _tokens[i];

            string marker =
                i == _position
                    ? ">"
                    : " ";

            context.Add(
                $"{marker} {i,5}: " +
                $"{token.Kind} '{token.Text}'");
        }

        return new InvalidOperationException(
            $"{message} Current token: {current}. " +
            $"Position: {_position}." +
            Environment.NewLine +
            "Token context:" +
            Environment.NewLine +
            string.Join(
                Environment.NewLine,
                context));
    }
}
