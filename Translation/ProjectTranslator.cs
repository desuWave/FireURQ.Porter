using System.Text;
using FireURQ.Porter.AST;
using FireURQ.Porter.Analysis;

namespace FireURQ.Porter.Translation;

public sealed class ProjectTranslator
{
    private readonly CSharpDeclarationTranslator _declarationTranslator;
    private readonly DelphiToCSharpTranslator _functionTranslator;
    private readonly TypeResolver? _resolver;
    private readonly IReadOnlyList<SemanticUnit> _units;
    private readonly bool _usesStreamRuntime;
    private readonly bool _usesJclStringListRuntime;
    private readonly bool _usesStringListRuntime;

    public ProjectTranslator() : this(null, null)
    {
    }

    private ProjectTranslator(
        TypeResolver? resolver,
        string? unitName,
        IReadOnlyList<SemanticUnit>? units = null,
        bool? usesStreamRuntime = null,
        bool? usesJclStringListRuntime = null,
        bool? usesStringListRuntime = null)
    {
        _resolver = resolver;
        _units = units ?? Array.Empty<SemanticUnit>();
        _usesStreamRuntime = usesStreamRuntime ??
            RequiresStreamRuntime(_units, resolver);
        _usesJclStringListRuntime = usesJclStringListRuntime ??
            RequiresJclStringListRuntime(_units, resolver);
        _usesStringListRuntime = usesStringListRuntime ??
            (resolver is not null &&
                RequiresListRuntime(_units, resolver,
                    "TStrings", "TStringList", "TStringListSortCompare"));
        _declarationTranslator = new CSharpDeclarationTranslator(resolver, unitName, _units);
        _functionTranslator = new DelphiToCSharpTranslator(resolver, unitName);
    }

    public IReadOnlyList<TranslationResult> Translate(
        IReadOnlyList<ProjectTranslationInput> inputs,
        string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var results = new List<TranslationResult>();

        string runtimeDirectory = Path.Combine(outputDirectory, "__runtime");
        Directory.CreateDirectory(runtimeDirectory);
        File.WriteAllText(
            Path.Combine(runtimeDirectory, "TObject.cs"),
            CSharpObjectRuntime.Source,
            Encoding.UTF8);
        File.WriteAllText(
            Path.Combine(runtimeDirectory, "Variant.cs"),
            CSharpVariantRuntime.Source,
            Encoding.UTF8);

        var resolver = new TypeResolver(
            inputs.Select(input => input.SemanticModel));
        var units = inputs.Select(input => input.SemanticModel).ToArray();
        bool usesStreamRuntime = RequiresStreamRuntime(units, resolver);
        bool usesJclStringListRuntime = RequiresJclStringListRuntime(units, resolver);
        bool usesStringListRuntime = RequiresListRuntime(
            units, resolver, "TStrings", "TStringList", "TStringListSortCompare");

        if (usesStreamRuntime)
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "Streams.cs"),
                CSharpStreamRuntime.Source,
                Encoding.UTF8);
        }

        if (usesJclStringListRuntime)
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "JclStringLists.cs"),
                CSharpJclStringListRuntime.Source,
                Encoding.UTF8);
        }

        if (RequiresListRuntime(
            inputs.Select(input => input.SemanticModel), resolver,
            "TList", "TObjectList"))
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "Lists.cs"),
                CSharpListRuntime.Source,
                Encoding.UTF8);
        }

        if (inputs.Any(input => input.SemanticModel.Name.Equals("f2FontGen", StringComparison.OrdinalIgnoreCase)) ||
            RequiresListRuntime(inputs.Select(input => input.SemanticModel), resolver,
                "IInterfaceList", "TInterfaceList"))
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "InterfaceLists.cs"),
                CSharpInterfaceListRuntime.Source,
                Encoding.UTF8);
        }

        if (RequiresListRuntime(
            inputs.Select(input => input.SemanticModel), resolver,
            "AnsiString"))
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "AnsiStrings.cs"),
                CSharpAnsiStringRuntime.Source,
                Encoding.UTF8);

            if (usesStreamRuntime)
            {
                File.WriteAllText(
                    Path.Combine(runtimeDirectory, "AnsiStringStreams.cs"),
                    CSharpAnsiStringStreamRuntime.Source,
                    Encoding.UTF8);
            }
        }

        if (usesJclStringListRuntime || usesStringListRuntime)
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "StringListCommon.cs"),
                CSharpStringListCommonRuntime.Source,
                Encoding.UTF8);
        }

        if (usesStringListRuntime)
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "StringLists.cs"),
                CSharpStringListRuntime.Source,
                Encoding.UTF8);
        }

        if (RequiresListRuntime(
            inputs.Select(input => input.SemanticModel), resolver,
            "TPoint", "TRect"))
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "Geometry.cs"),
                CSharpGeometryRuntime.Source,
                Encoding.UTF8);
        }

        if (RequiresListRuntime(
            inputs.Select(input => input.SemanticModel), resolver,
            "TD3DXImageInfo"))
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "D3DX8.cs"),
                CSharpD3DX8Runtime.Source,
                Encoding.UTF8);
        }

        if (inputs.Any(input => input.SemanticModel.Name.Equals(
                "d2dCore", StringComparison.OrdinalIgnoreCase)))
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "D2dLogFormat.cs"),
                CSharpD2dLogFormatRuntime.Source,
                Encoding.UTF8);
        }

        if (RequiresListRuntime(
            inputs.Select(input => input.SemanticModel), resolver,
            "D3DADAPTER_IDENTIFIER8"))
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, "D3D8Adapter.cs"),
                CSharpD3D8AdapterRuntime.Source,
                Encoding.UTF8);
        }

        var moduleNames = inputs.Where(EmitsModule)
            .Select(input => input.SemanticModel.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (ProjectTranslationInput input in inputs)
        {
            var unitTranslator = new ProjectTranslator(
                resolver, input.SemanticModel.Name,
                units, usesStreamRuntime,
                usesJclStringListRuntime, usesStringListRuntime);

            results.Add(unitTranslator.TranslateUnit(input, outputDirectory, moduleNames));
        }

        return results;
    }

    private static bool RequiresListRuntime(
        IEnumerable<SemanticUnit> units,
        TypeResolver resolver,
        params string[] runtimeTypeNames)
    {
        foreach (SemanticUnit unit in units)
        {
            var types = new List<string>();
            types.AddRange(unit.Types.Select(type => type.Definition));
            types.AddRange(unit.Variables.Select(variable => variable.Type));
            foreach (SemanticFunction function in unit.Functions)
            {
                types.Add(function.ReturnType);
                types.AddRange(function.Parameters.Select(parameter => parameter.Type));
                types.AddRange(function.LocalVariables.Select(variable => variable.Type));
            }
            foreach (SemanticClass owner in unit.Classes)
            {
                types.Add(owner.BaseType ?? string.Empty);
                foreach (SemanticMember member in owner.Members)
                {
                    types.Add(member.Type);
                    types.AddRange(member.Parameters.Select(parameter => parameter.Type));
                }
            }
            foreach (SemanticInterface owner in unit.Interfaces)
            {
                foreach (SemanticMember member in owner.Members)
                {
                    types.Add(member.Type);
                    types.AddRange(member.Parameters.Select(parameter => parameter.Type));
                }
            }

            foreach (string name in runtimeTypeNames)
            {
                TypeResolution resolution = resolver.Resolve(name, unit.Name);
                if (!resolution.IsResolved || resolution.Chain.Count > 0)
                    continue;

                if (types.Any(type => !string.IsNullOrWhiteSpace(type) &&
                    System.Text.RegularExpressions.Regex.IsMatch(
                        type,
                        @"(?<![\w.])" + name + @"(?!\w)",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase |
                        System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
                    return true;
            }
        }
        return false;
    }
    private static bool RequiresJclStringListRuntime(
        IEnumerable<SemanticUnit> units,
        TypeResolver? resolver)
    {
        if (resolver is null)
            return false;

        foreach (SemanticUnit unit in units)
        {
            // A project declaration with this name takes precedence.
            TypeResolution resolution = resolver.Resolve("IJclStringList", unit.Name);
            if (!resolution.IsResolved || resolution.Chain.Count > 0)
                continue;

            var types = new List<string>();
            types.AddRange(unit.Types.Select(type => type.Definition));
            types.AddRange(unit.Variables.Select(variable => variable.Type));

            foreach (SemanticFunction function in unit.Functions)
            {
                types.Add(function.ReturnType);
                types.AddRange(function.Parameters.Select(parameter => parameter.Type));
                types.AddRange(function.LocalVariables.Select(variable => variable.Type));
            }

            foreach (SemanticClass owner in unit.Classes)
            {
                types.Add(owner.BaseType ?? string.Empty);
                foreach (SemanticMember member in owner.Members)
                {
                    types.Add(member.Type);
                    types.AddRange(member.Parameters.Select(parameter => parameter.Type));
                }
            }

            foreach (SemanticInterface owner in unit.Interfaces)
            {
                foreach (SemanticMember member in owner.Members)
                {
                    types.Add(member.Type);
                    types.AddRange(member.Parameters.Select(parameter => parameter.Type));
                }
            }

            if (types.Any(type => !string.IsNullOrWhiteSpace(type) &&
                System.Text.RegularExpressions.Regex.IsMatch(
                    type,
                    @"(?<![\w.])IJclStringList(?!\w)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase |
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool RequiresStreamRuntime(
        IEnumerable<SemanticUnit> units,
        TypeResolver? resolver)
    {
        if (resolver is null)
            return false;

        foreach (SemanticUnit unit in units)
        {
            var types = new List<string>();
            types.AddRange(unit.Types.Select(type => type.Definition));
            types.AddRange(unit.Variables.Select(variable => variable.Type));
            foreach (SemanticFunction function in unit.Functions)
            {
                types.Add(function.ReturnType);
                types.AddRange(function.Parameters.Select(parameter => parameter.Type));
                types.AddRange(function.LocalVariables.Select(variable => variable.Type));
            }

            foreach (SemanticClass owner in unit.Classes)
            {
                types.Add(owner.BaseType ?? string.Empty);
                foreach (SemanticMember member in owner.Members)
                {
                    types.Add(member.Type);
                    types.AddRange(member.Parameters.Select(parameter => parameter.Type));
                }
            }

            foreach (SemanticInterface owner in unit.Interfaces)
            {
                foreach (SemanticMember member in owner.Members)
                {
                    types.Add(member.Type);
                    types.AddRange(member.Parameters.Select(parameter => parameter.Type));
                }
            }

            if (types.Where(type => !string.IsNullOrWhiteSpace(type)).Any(type =>
                resolver.IsInheritedTStreamOperation(type, "Read", unit.Name)))
                return true;
        }

        return false;
    }

    internal static bool UsesManagedStandaloneClass(string unitName, string className) =>
        (unitName.Equals("d2dGIF", StringComparison.OrdinalIgnoreCase) &&
         className.Equals("Td2dGIFSprite", StringComparison.OrdinalIgnoreCase)) ||
        (unitName.Equals("SimpleXML", StringComparison.OrdinalIgnoreCase) &&
         className.ToUpperInvariant() is
             "TXMLTOKEN" or "TXMLSTRSOURCE" or "TXMLSTMSOURCE" or
             "TBINXMLREADER" or "TSTMXMLREADER" or "TSTRXMLREADER" or
             "TBINXMLWRITER" or "TSTMXMLWRITER" or "TSTRXMLWRITER");

    private static bool EmitsModule(ProjectTranslationInput input) =>
        input.SemanticModel.Variables.Count > 0 || input.SemanticModel.Constants.Count > 0 ||
        input.Bodies.Any(body => body.Body.OwnerKind == BodyTokenAnalyzer.BodyOwnerKind.TopLevel &&
            body.Body.BodyTokens.Count > 0);

    private static void WriteResourceStrings(SemanticUnit unit, string outputFile)
    {
        var resources = unit.Constants.Where(item => item.IsResourceString).ToArray();
        string file = Path.Combine(Path.GetDirectoryName(outputFile)!, $"FireURQ.{unit.Name}.resources");
        if (resources.Length == 0)
        {
            File.Delete(file);
            return;
        }
        using var writer = new System.Resources.ResourceWriter(file);
        foreach (var resource in resources)
            writer.AddResource(resource.Name, DecodeResourceLiteral(resource.Value));
    }

    private static string DecodeResourceLiteral(string source)
    {
        var value = new StringBuilder();
        int i = 0;
        while (i < source.Length)
        {
            char c = source[i++];
            if (char.IsWhiteSpace(c) || c == '+') continue;
            if (c == '\'')
            {
                for (;;)
                {
                    if (i == source.Length) throw new FormatException("Unterminated resource string.");
                    char next = source[i++];
                    if (next != '\'') { value.Append(next); continue; }
                    if (i == source.Length || source[i] != '\'') break;
                    value.Append(source[i++]);
                }
                continue;
            }
            if (c == '^')
            {
                while (i < source.Length && char.IsWhiteSpace(source[i])) i++;
                if (i == source.Length || char.ToUpperInvariant(source[i]) is < 'A' or > 'Z')
                    throw new FormatException("Invalid control character in resource string.");
                value.Append((char)(char.ToUpperInvariant(source[i++]) - 'A' + 1));
                continue;
            }
            if (c == '#')
            {
                bool hex = i < source.Length && source[i] == '$';
                if (hex) i++;
                int start = i;
                while (i < source.Length && (hex ? Uri.IsHexDigit(source[i]) : char.IsAsciiDigit(source[i]))) i++;
                value.Append(checked((char)Convert.ToInt32(source[start..i], hex ? 16 : 10)));
                continue;
            }
            throw new FormatException($"Unsupported resource string expression at '{source[(i - 1)..]}'.");
        }
        return value.ToString();
    }

    private TranslationResult TranslateUnit(
        ProjectTranslationInput input,
        string outputDirectory, IReadOnlySet<string> moduleNames)
    {
        string rootName = new DirectoryInfo(input.RootPath).Name;
        string relativePath = Path.GetRelativePath(input.RootPath, input.FilePath);
        string outputRelativePath = Path.ChangeExtension(relativePath, ".cs");
        string outputFile = Path.Combine(outputDirectory, rootName, outputRelativePath);

        try
        {
            string? outputParent = Path.GetDirectoryName(outputFile);
            if (!string.IsNullOrWhiteSpace(outputParent))
                Directory.CreateDirectory(outputParent);

            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated />");
            builder.AppendLine($"// Source: {input.FilePath}");
            builder.AppendLine();
            builder.AppendLine("using System;");
            builder.AppendLine("using System.Collections.Generic;");
            builder.AppendLine("using System.Linq;");
            builder.AppendLine("using System.Runtime.InteropServices;");
            builder.AppendLine("using FireURQ.Runtime;");
            var visibleUnits = _units
                .Where(unit =>
                    unit.Name.Equals(input.SemanticModel.Name, StringComparison.OrdinalIgnoreCase) ||
                    input.SemanticModel.Uses.Any(name =>
                        name.Equals(unit.Name, StringComparison.OrdinalIgnoreCase)))
                .DistinctBy(unit => unit.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (SemanticUnit module in visibleUnits.Where(unit => moduleNames.Contains(unit.Name)))
                builder.AppendLine($"using static global::{module.Name}Module;");
            foreach (string enumName in visibleUnits.SelectMany(unit => unit.Types)
                .Where(type => type.Kind.Equals("Enum", StringComparison.OrdinalIgnoreCase))
                .Select(type => type.Name).Distinct(StringComparer.OrdinalIgnoreCase))
                builder.AppendLine($"using static global::{enumName};");
            builder.AppendLine("using static global::FireURQ.Runtime.DelphiVariants;");
            if (input.SemanticModel.Name.Equals("f2FontGen", StringComparison.OrdinalIgnoreCase))
            {
                builder.AppendLine("using static global::FireURQ.Runtime.GdiPlusFontBitmaps;");
                builder.AppendLine("using static global::FireURQ.Runtime.DelphiJclIntfLists;");
                builder.AppendLine("using IStream = global::System.Runtime.InteropServices.ComTypes.IStream;");
                builder.AppendLine("using TStatus = global::System.Int32;");
            }
            if (_usesJclStringListRuntime)
                builder.AppendLine("using static global::FireURQ.Runtime.DelphiJclStringLists;");
            if (_usesJclStringListRuntime || _usesStringListRuntime)
                builder.AppendLine("using static global::FireURQ.Runtime.TDuplicates;");
            if (_usesStreamRuntime)
                builder.AppendLine("using static global::FireURQ.Runtime.DelphiStreamConstants;");
            builder.AppendLine();

            WriteResourceStrings(input.SemanticModel, outputFile);
            var declarationModel = input.SemanticModel with
            {
                Classes = input.SemanticModel.Classes.Where(owner =>
                    !UsesManagedStandaloneClass(input.SemanticModel.Name, owner.Name)).ToArray()
            };
            string declarations = _declarationTranslator.Translate(declarationModel);
            if (!string.IsNullOrWhiteSpace(declarations))
                builder.AppendLine(declarations);

            string moduleMembers = _declarationTranslator.TranslateModuleMembers(input.SemanticModel);
            if (moduleNames.Contains(input.SemanticModel.Name))
            {
                builder.AppendLine($"public static class {input.SemanticModel.Name}Module");
                builder.AppendLine("{");

                if (!string.IsNullOrWhiteSpace(moduleMembers))
                {
                    foreach (string line in moduleMembers.Split('\n'))
                        builder.AppendLine("    " + line.TrimEnd('\r'));
                    builder.AppendLine();
                }

                int functionsTranslated = AppendTopLevelImplementations(
                    builder,
                    input);

                builder.AppendLine("}");
                builder.AppendLine();

                int classFunctionsTranslated = AppendClassImplementations(
                    builder,
                    input);

                string outputText = AdaptD2dRenderTargets(input.SemanticModel.Name, builder.ToString());
                File.WriteAllText(outputFile, outputText, Encoding.UTF8);

                return new TranslationResult(
                    input.FilePath,
                    outputFile,
                    true,
                    functionsTranslated + classFunctionsTranslated,
                    CountTodos(outputText),
                    null);
            }

            int onlyClassFunctionsTranslated = AppendClassImplementations(builder, input);
            string finalOutput = AdaptD2dRenderTargets(input.SemanticModel.Name, builder.ToString());
            File.WriteAllText(outputFile, finalOutput, Encoding.UTF8);

            return new TranslationResult(
                input.FilePath,
                outputFile,
                true,
                onlyClassFunctionsTranslated,
                CountTodos(finalOutput),
                null);
        }
        catch (Exception ex)
        {
            return new TranslationResult(input.FilePath, outputFile, false, 0, 0, ex.ToString());
        }
    }


    private static string AdaptD2dRenderTargets(string unitName, string source)
    {
        // Render targets contain COM references and are used by identity in D2D.
        if (unitName.Equals("d2dTypes", StringComparison.OrdinalIgnoreCase))
        {
            return source
                .Replace("using Pd2dRenderTarget = global::System.IntPtr;", "")
                .Replace("public struct Td2dRenderTarget", "public sealed class Td2dRenderTarget");
        }

        if (!unitName.Equals("d2dCore", StringComparison.OrdinalIgnoreCase))
            return source;

        source = global::System.Text.RegularExpressions.Regex.Replace(
            source, @"\bIntPtr(?=\s+(?:aTarget|l_Target|f_CurTarget|Target_Create)\b)", "Td2dRenderTarget");
        source = global::System.Text.RegularExpressions.Regex.Replace(
            source, @"\b(aTarget|l_Target)\s*!=\s*(?:global::System\.)?IntPtr\.Zero\b", "$1 != null");

        return source
            .Replace("f_Instance = unchecked((uint)(0));", "f_Instance = IntPtr.Zero;")
            .Replace("TKeyboardState l_KbdState = default!;", "TKeyboardState l_KbdState = new byte[256];")
            .Replace("if (l_Pnt.X != c_NoMouseCoord)", "if (aX != c_NoMouseCoord)")
            .Replace("ToAscii(aKey, aScan, l_KbdState, /* TODO: Delphi address-of */ l_Event.KeyChar, 0);",
                "DelphiSystem.Dereference<Td2dInputEvent>(l_Event).KeyChar = DelphiWindows.TranslateKey(aKey, aScan, l_KbdState);")
            .Replace("cModeNames[FormatID(f_D3DPP.BackBufferFormat)]", "FormatID(f_D3DPP.BackBufferFormat) switch { 1 => \"R5G6B5\", 2 => \"X1R5G5B5\", 3 => \"A1R5G5B5\", 4 => \"X8R8G8B8\", 5 => \"A8R8G8B8\", _ => \"UNKNOWN\" }")
            .Replace("I = (f_PrimCount * D2DPRIM_LINES);", "I = checked((int)(f_PrimCount * D2DPRIM_LINES));")
            .Replace("PLongWord(aData) == 0x20534444", "aData != IntPtr.Zero && aSize >= 4 && Marshal.ReadInt32(aData) == 0x20534444")
            .Replace("char[] TempPath = default!;", "").Replace("char[] TempFile = default!;", "")
            .Replace("Windows.GetTempPath(MAX_PATH, TempPath);", "")
            .Replace("Windows.GetTempFileName(TempPath, \"bass\", 0, TempFile);", "")
            .Replace("f_MusicMidiTempFile = TempFile;", "f_MusicMidiTempFile = System.IO.Path.GetTempFileName();")
            .Replace("SetWindowText(f_WHandle, PChar(f_WindowTitle));", "DelphiWindows.SetWindowText(f_WHandle, f_WindowTitle);")
            .Replace("PlaySound(null, 0, 0)", "PlaySound(IntPtr.Zero, 0, 0)")
            .Replace("PlaySound(PAnsiChar(l_Data)", "PlaySound(l_Data")
            .Replace("TMidiOutCaps l_MidiOutCaps = default!;", "")
            .Replace("I <= (midiOutGetNumDevs - 1)", "I < DelphiWindows.MidiDeviceCount()")
            .Replace("MidiOutGetDevCaps(I, /* TODO: Delphi address-of */ l_MidiOutCaps, SizeOf(l_MidiOutCaps));", "")
            .Replace("l_MidiOutCaps.wTechnology == MOD_SWSYNTH", "DelphiWindows.IsSoftwareSynth(I)")
            .Replace("DateTimeToString(l_Str, \"dddddd, tt\", Now);", "l_Str = DateTime.Now.ToString(global::System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.LongDatePattern + \", \" + global::System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.LongTimePattern);")
            .Replace("l_Width = (f_ScreenWidth +", "l_Width = (checked((int)f_ScreenWidth) +")
            .Replace("l_Height = ((f_ScreenHeight +", "l_Height = ((checked((int)f_ScreenHeight) +")
            .Replace("result = l_Desc.Width;", "result = checked((int)l_Desc.Width);")
            .Replace("result = l_Desc.Height;", "result = checked((int)l_Desc.Height);")
            // No unit in the release calls TThread.Synchronize or queues work in the Delphi RTL.
            .Replace("CheckSynchronize();", "// No Delphi RTL synchronization queue in the managed game loop.")
            .Replace("TList f_Targets;", "List<Td2dRenderTarget> f_Targets;")
            .Replace("f_Targets = TList.Create();", "f_Targets = new List<Td2dRenderTarget>();")
            .Replace("f_Targets.Free();", "ClearTargets();")
            .Replace("f_Targets.Pack();", "f_CurTarget = null;")
            .Replace("Pd2dRenderTarget(f_Targets.Items[I])", "f_Targets[I]")
            .Replace("Dispose(f_Targets[I]);", "ReleaseTargetResources(f_Targets[I]);")
            .Replace("Dispose(Pd2dRenderTarget(f_Targets.Items[l_Idx]));",
                "ReleaseTargetResources(f_Targets[l_Idx]);")
            .Replace("f_Targets.Delete(l_Idx);", "f_Targets.RemoveAt(l_Idx);")
            .Replace("if (aTarget != f_CurTarget)",
                "if (!ReferenceEquals(aTarget, f_CurTarget) || (aTarget != null && aTarget.Tex == null))")
            .Replace("aTarget.Tex.GetSurfaceLevel(0, out l_Surf);",
                "if (aTarget.Tex == null || aTarget.Tex.GetSurfaceLevel(0, out l_Surf) < 0) return false;")
            .Replace("f_D3DDevice.SetRenderState(D3DRS_ZENABLE, D3DZB_TRUE);",
                "global::FireURQ.Runtime.D3D8.SetRenderState(f_D3DDevice, global::FireURQ.Runtime.D3D8.D3DRS_ZENABLE, global::FireURQ.Runtime.D3D8.D3DZB_TRUE);")
            .Replace("f_D3DDevice.SetRenderState(D3DRS_ZENABLE, D3DZB_FALSE);",
                "global::FireURQ.Runtime.D3D8.SetRenderState(f_D3DDevice, global::FireURQ.Runtime.D3D8.D3DRS_ZENABLE, global::FireURQ.Runtime.D3D8.D3DZB_FALSE);")
            .Replace("TD3DMatrix l_Temp;", "")
            .Replace("D3DXMatrixScaling(f_matProj, 1.0, ( - 1.0), 1.0);", """
f_matProj = new TD3DMatrix
        {
            _11 = 2f / aWidth,
            _22 = -2f / aHeight,
            _33 = 1f,
            _41 = -1f - 1f / aWidth,
            _42 = 1f + 1f / aHeight,
            _44 = 1f
        };
""")
            .Replace("D3DXMatrixTranslation(l_Temp, ( - 0.5), (aHeight + 0.5), 0.0);", "")
            .Replace("D3DXMatrixMultiply(f_matProj, f_matProj, l_Temp);", "")
            .Replace("D3DXMatrixOrthoOffCenterLH(l_Temp, 0, aWidth, 0, aHeight, 0, 1.0);", "")
            .Replace("D3DXMatrixIdentity(f_matView);",
                "f_matView = new TD3DMatrix { _11 = 1f, _22 = 1f, _33 = 1f, _44 = 1f };")
            .Replace("f_D3DDevice.SetTransform(D3DTS_PROJECTION, f_matProj);",
                "f_D3DDevice.SetTransform(3, ref f_matProj);")
            .Replace("f_D3DDevice.SetTransform(D3DTS_VIEW, f_matView);",
                "f_D3DDevice.SetTransform(2, ref f_matView);")
            .Replace("New(l_Target);", "l_Target = new Td2dRenderTarget();")
            .Replace("Dispose(l_Target);", "ReleaseTargetResources(l_Target);")
            .Replace("if (~(f_CurTarget != null))", "if (f_CurTarget == null)")
            .Replace("if (~(f_D3DDevice != null))", "if (f_D3DDevice == null)")
            .Replace("f_D3DDevice.TestCooperativeLevel == D3DERR_DEVICELOST",
                "f_D3DDevice.TestCooperativeLevel() == unchecked((int)0x88760868)")
            .Replace("f_D3DDevice.Reset(ref f_D3DPP);",
                "if (f_D3DDevice.Reset(ref f_D3DPP) < 0) return;")
            .Replace("Failed(D3DXCreateTexture(f_D3DDevice, aWidth, aHeight, 1, D3DUSAGE_RENDERTARGET, f_D3DPP.BackBufferFormat, D3DPOOL_DEFAULT, l_Target.Tex))",
                "f_D3DDevice.CreateTexture(unchecked((uint)aWidth), unchecked((uint)aHeight), 1, 1u, f_D3DPP.BackBufferFormat, 0, out l_Target.Tex) < 0")
            .Replace("D3DXCreateTexture(f_D3DDevice, l_Target.Width, l_Target.Height, 1, D3DUSAGE_RENDERTARGET, f_D3DPP.BackBufferFormat, D3DPOOL_DEFAULT, l_Target.Tex);",
                "f_D3DDevice.CreateTexture(unchecked((uint)l_Target.Width), unchecked((uint)l_Target.Height), 1, 1u, f_D3DPP.BackBufferFormat, 0, out l_Target.Tex);")
            .Replace("l_Target.Tex.GetLevelDesc(0, l_Desc);",
                "if (l_Target.Tex.GetLevelDesc(0, out l_Desc) < 0) { ReleaseTargetResources(l_Target); return null; }")
            .Replace("l_Target.Width = l_Desc.Width;", "l_Target.Width = unchecked((int)l_Desc.Width);")
            .Replace("l_Target.Height = l_Desc.Height;", "l_Target.Height = unchecked((int)l_Desc.Height);")
            .Replace("void ClearTargets()", """
static void ReleaseTargetResources(Td2dRenderTarget target)
    {
        target.Depth = null;
        target.Tex = null;
    }

    internal void ClearTargets()
""");
    }

    private int AppendTopLevelImplementations(
        StringBuilder builder,
        ProjectTranslationInput input)
    {
        int translatedCount = 0;

        foreach (var body in input.Bodies)
        {
            if (body.Body.OwnerKind != BodyTokenAnalyzer.BodyOwnerKind.TopLevel ||
                body.Body.BodyTokens.Count == 0)
                continue;

            SemanticFunction? function = MatchFunction(input.Unit, body.Body, input.SemanticModel);
            if (function is null)
            {
                builder.AppendLine($"    // TODO: Unmatched Delphi implementation: {body.Body.Name}");
                builder.AppendLine();
                continue;
            }

            string translated = _functionTranslator.TranslateFunction(function, body.Behavior);
            if (input.Unit.Name.Equals("MD5", StringComparison.OrdinalIgnoreCase))
            {
                string? call = function.Name switch
                {
                    "MD5Init" => "Init(ref Context)",
                    "MD5Update" => "Update(ref Context, Input, InputLen)",
                    "MD5Final" => "Finish(ref Digest, ref Context)",
                    "MD5Stream" => "FromStream(Stream)",
                    "MD5String" => "FromString(S)",
                    "MD5Buffer" => "FromBuffer(Buffer, Size)",
                    _ => null
                };
                if (call is not null)
                    translated = translated.Split('\n')[0].TrimEnd() + " => global::FireURQ.Runtime.QuestMd5." + call + ";";
            }
            if (input.Unit.Name.Equals("f2FontLoad", StringComparison.OrdinalIgnoreCase) &&
                function.Name == "GetFontsFolder" && function.Parameters.Count == 0)
                translated = translated.Split('\n')[0].TrimEnd() +
                    " => global::System.Environment.GetFolderPath(global::System.Environment.SpecialFolder.Fonts);";
            if (input.Unit.Name.Equals("f2Utils", StringComparison.OrdinalIgnoreCase))
            {
                string? operation = function.Name switch
                {
                    "OpenFileDlg" => "Select(aHandle, aTitle, aFilter, IntPtr.Zero, false)",
                    "SaveFileDlg" => "Select(aHandle, aTitle, aFilter, aDefExt, true)",
                    "IsDirWritable" => "IsDirWritable(aDir)",
                    _ => null
                };
                if (operation is not null)
                    translated = translated.Split('\n')[0].TrimEnd() + " => global::FireURQ.Runtime.QuestFileDialog." + operation + ";";
            }
            if (input.Unit.Name == "d2dFormattedText" && function.Name == "TextChunkType2Class")
                foreach (string chunk in new[] { "Td2dStringChunk", "Td2dLinkChunk", "Td2dPictureChunk" })
                    translated = translated.Replace("result = " + chunk + ";", "result = typeof(" + chunk + ");");
            if (input.Unit.Name == "d2dFormattedText" && function.Name == "d2dLoadChunk")
                translated = translated.Replace("l_ChunkClass.Create;", "(Td2dCustomTextChunk)Activator.CreateInstance(l_ChunkClass)!;");
            if (input.Unit.Name == "d2dUtils")
                translated = translated.Replace("global::FireURQ.Runtime.DelphiSystem.FillChar(ref result, checked((int)(SizeOf(Td2dQuad))), checked((int)(0)));",
                    "result = new Td2dQuad { V = new Td2dVertex[4] };");
            // These three Delphi entry points alias mutable AnsiString storage as raw bytes.
            // Keep the published signatures and cross into managed text after binary decoding.
            if (input.Unit.Name.Equals("furqLoader", StringComparison.OrdinalIgnoreCase) &&
                function.Parameters.Count == 1 && function.Parameters[0].Type.Equals("TStream", StringComparison.OrdinalIgnoreCase) &&
                function.Name is "FURQLoadQST" or "FURQLoadQS1" or "FURQLoadQS2")
            {
                string signature = translated.Split('\n')[0].TrimEnd();
                translated = $"{signature} => global::FireURQ.Runtime.QuestStreamReader.{function.Name}({function.Parameters[0].Name});";
            }
            if (input.Unit.Name.Equals("SimpleXML", StringComparison.OrdinalIgnoreCase))
            {
                if (function.Name == "GetIndentStr")
                    translated = translated.Split('\n')[0].TrimEnd() +
                        " => string.Concat(Enumerable.Repeat(DefaultIndentText, FGetXMLIntend));";
                string? codec = function.Name switch
                {
                    "BinToBase64" => "Encode(aBin, aSize, aMaxLineLength)",
                    "Base64ToBin" => "Decode(aBase64)",
                    "OctetToChars" => "EncodeBlock(po, aCount, pc)",
                    "CharsToOctet" => "DecodeBlock(c, o)",
                    _ => null
                };
                if (codec is not null)
                    translated = translated.Split('\n')[0].TrimEnd() + " => global::FireURQ.Runtime.SimpleXmlBase64." + codec + ";";
            }
            if (input.Unit.Name.Equals("d2dZipPack", StringComparison.OrdinalIgnoreCase) && function.Name == "ZipCRC32")
                translated = translated.Split('\n')[0].TrimEnd() + " => global::FireURQ.Runtime.ZipPackInput.Crc32(aBuffer, aLength);";
            string modifier = input.Unit.Name.Equals("f2LinkParser", StringComparison.OrdinalIgnoreCase) &&
                function.Name.Equals("GetLinkRegEx", StringComparison.OrdinalIgnoreCase)
                ? "private static "
                : "public static ";
            if (input.Unit.Name.Equals("MD5", StringComparison.OrdinalIgnoreCase) && function.Name == "MD5Buffer")
            {
                builder.AppendLine("""
    public static TMD5Digest MD5Buffer<T>(in T value, int size) where T : unmanaged =>
        global::FireURQ.Runtime.QuestMd5.FromValue(in value, size);

    public static TMD5Digest MD5Buffer<T>(T[] values, int size) where T : unmanaged =>
        global::FireURQ.Runtime.QuestMd5.FromArray(values, size);

    public static TMD5Digest MD5Buffer(IntPtr address, int size) =>
        global::FireURQ.Runtime.QuestMd5.FromBuffer(address, size);
""");
            }
            builder.Append(IndentAndModifySignature(translated, modifier, 1));
            builder.AppendLine();
            translatedCount++;
        }

        return translatedCount;
    }

    private int AppendClassImplementations(
        StringBuilder builder,
        ProjectTranslationInput input)
    {
        int translatedCount = 0;

        var classBodies = input.Bodies
            .Where(body =>
                body.Body.OwnerKind == BodyTokenAnalyzer.BodyOwnerKind.Class &&
                body.Body.BodyTokens.Count > 0)
            .ToList();

        foreach (var group in classBodies.GroupBy(body => GetOwnerName(body.Body.Name)))
        {
            if (UsesManagedStandaloneClass(input.SemanticModel.Name, group.Key))
                continue;

            builder.AppendLine($"public partial class {group.Key}");
            builder.AppendLine("{");

            // The Delphi allocator calls NewInstance before every descendant constructor.
            if (input.Unit.Name.Equals("d2dClasses", StringComparison.OrdinalIgnoreCase) && group.Key == "Td2dProtoObjectPrim")
                builder.AppendLine("    private GCHandle objectHandle;\n    public Td2dProtoObjectPrim() { f_RefCount = 1; }");
            if (input.Unit.Name == "f2Skins" && group.Key == "Tf2Skin")
                builder.AppendLine("    private sealed class SkinCreationFailedException : Exception { }");

            foreach (var body in group)
            {
                SemanticFunction? function = MatchFunction(input.Unit, body.Body, input.SemanticModel);
                if (function is null)
                {
                    builder.AppendLine($"    // TODO: Unmatched Delphi method implementation: {body.Body.Name}");
                    builder.AppendLine();
                    continue;
                }

                if (input.Unit.Name.Equals("SimpleXML", StringComparison.OrdinalIgnoreCase) && group.Key == "TXmlSource" &&
                    function.Name is "AcceptToken" or "ExpectText" or "ParseTo" or "ExpectDecimalInteger" or "ExpectHexInteger")
                    continue; // Managed text and delimiter operations in SimpleXmlTextSource.

                if (input.Unit.Name.Equals("SimpleXML", StringComparison.OrdinalIgnoreCase) &&
                    group.Key == "TXmlNode" && function.Name == "SetNameTable")
                    continue; // Managed subtree remapping in SimpleXmlNodeNames.

                if (input.Unit.Name.Equals("f2FontGen", StringComparison.OrdinalIgnoreCase) &&
                    group.Key == "TfgFont" && function.Name == "Build")
                    continue; // Windows private-font outlines are rasterized in FontAtlasBuilder.

                if (input.Unit.Name.Equals("furqContext", StringComparison.OrdinalIgnoreCase) &&
                    group.Key == "TFURQCode" && function.Name == "CalcSourceHash")
                    continue; // Hash the decoded quest lines through the release encoding in QuestSourceHash.

                // Route base-typed Windows context output to the text buffer.
                if (input.SemanticModel.Name.Equals("furqContext", StringComparison.OrdinalIgnoreCase) &&
                    group.Key.Equals("TFURQWinContext", StringComparison.OrdinalIgnoreCase) &&
                    function.Name.Equals("OutText", StringComparison.OrdinalIgnoreCase) &&
                    function.IsProcedure && !function.IsClassMethod &&
                    function.Parameters.Count == 1 &&
                    function.Parameters[0].Kind.Equals("const", StringComparison.OrdinalIgnoreCase) &&
                    function.Parameters[0].Type.Equals("string", StringComparison.OrdinalIgnoreCase) &&
                    !function.Modifiers.Contains("override", StringComparer.OrdinalIgnoreCase))
                {
                    function = function with
                    {
                        Modifiers = function.Modifiers.Append("override").ToArray()
                    };
                }

                function = NormalizeOverrideVisibility(
                    function, group.Key, input.SemanticModel);
                string translated = _functionTranslator.TranslateFunction(
                    function, body.Behavior, manageDestructorLifetime: true, ownerClass: group.Key);
                if (input.Unit.Name.Equals("f2Decorators", StringComparison.OrdinalIgnoreCase) &&
                    group.Key == "Tf2DecoratorList" && function.Name == "Create" && function.Parameters.Count == 0)
                    translated = translated.Replace("    base.Create();", "    // CLR allocation has already initialized the TStringList base.");
                if (input.Unit.Name.Equals("f2Application", StringComparison.OrdinalIgnoreCase) && group.Key == "Tf2Application")
                {
                    if (function.Name is "Create" or "pm_GetSavePath")
                        translated = translated.Replace("char[] l_Path = default!;", "string l_Path;")
                            .Replace("SHGetSpecialFolderPath(0, /* TODO: Delphi address-of */ l_Path, CSIDL_APPDATA, true)",
                                "global::FireURQ.Runtime.DelphiFiles.TryGetApplicationData(out l_Path)");
                    if (function.Name == "pm_GetSavePath")
                        translated = translated.Replace("f_SavePath = (((IncludeTrailingPathDelimiter(l_Path)", "f_SavePath = AnsiString.FromSystemText((((IncludeTrailingPathDelimiter(l_Path)")
                            .Replace("MD5DigestToStr(MD5File(QuestFileName)));", "MD5DigestToStr(MD5File(QuestFileName))));");
                    if (function.Name == "pm_GetSettingsStorage")
                        translated = translated.Replace("__New_Create<Tf2SettingsStorage>((IncludeTrailingPathDelimiter(SavePath) + ChangeFileExt(l_FileName, c_sGssExt)))",
                            "__New_Create<Tf2SettingsStorage>(AnsiString.FromSystemText(IncludeTrailingPathDelimiter(SavePath) + ChangeFileExt(l_FileName, c_sGssExt)))");
                }
                if (input.Unit.Name == "f2ScnMain" && group.Key == "Tf2MainScene" && function.Name == "DoLoad")
                {
                    foreach (string type in new[] { "Tf2Interpreter", "Tf2Clipboard", "Tf2SaveLoadManager" })
                        translated = translated.Replace(type + ".Create;", "new " + type + "();");
                    translated = translated.Replace("(f_MenuFont, default)", "(f_MenuFont, (Td2dMenuItem)null!)")
                        .Replace("OnError = RuntimeErrorHandler;", "OnError = RunTimeErrorHandler;")
                        .Replace("((gD2DE.ScreenWidth - 20) - l_Left)", "(unchecked((int)gD2DE.ScreenWidth) - 20 - l_Left)")
                        .Replace("((gD2DE.ScreenHeight - 10) - l_Top)", "(unchecked((int)gD2DE.ScreenHeight) - 10 - l_Top)");
                }
                if (input.Unit.Name == "d2dGUIMenus" && group.Key == "Td2dMenu")
                    translated = translated.Replace("Td2dMenu.Create(this, aIdx)", "Td2dMenu.__New_Create<Td2dMenu>(this, aIdx)")
                        .Replace("Submenu.Popup(l_SubX, l_SubY)", "Submenu.Popup(l_SubX, l_SubY, alTopLeft)");
                if (input.Unit.Name == "d2dFormattedText")
                    translated = translated.Replace("l_LastBreak = cZeroPos;", "l_LastBreak = default;");
                if (input.Unit.Name == "f2TextPane" && group.Key == "Tf2TextPane")
                    translated = translated.Replace("aCaption = Format(", "aCaption = global::FireURQ.Runtime.DelphiText.Format(");
                if (input.Unit.Name == "f2ScnMain" && group.Key == "Tf2MainScene")
                    translated = translated.Replace("cNonProcessedKeys.Contains(theEvent.KeyCode)",
                        "(theEvent.KeyCode is >= 0 and <= 255 && cNonProcessedKeys.Contains((byte)theEvent.KeyCode))");
                if (input.Unit.Name == "d2dUtils")
                {
                    string? operation = (group.Key, function.Name) switch
                    {
                        ("Td2dFiler", "WriteString") => "WriteText(f_Stream, aString)",
                        ("Td2dFiler", "ReadString") => "ReadText(f_Stream)",
                        ("Td2dMemoryStream", "ExtractMemory") => "CopyMemory(this, theSize)",
                        _ => null
                    };
                    if (operation is not null)
                        translated = translated.Split('\n')[0].TrimEnd() + " => global::FireURQ.Runtime.D2dResourceData." + operation + ";";
                }
                if (input.Unit.Name == "d2dFont")
                {
                    translated = translated.Replace("global::FireURQ.Runtime.DelphiSystem.FillChar(ref f_Letters, checked((int)(SizeOf(f_Letters))), checked((int)(0)));", "Array.Clear(f_Letters);")
                        .Replace("Texture_Load(PAnsiChar(l_TempStr)", "Texture_Load(l_TempStr");
                    foreach (var (destination, length, release) in new[] { ("l_XML", "l_XMLLen", "gD2DE.Resource_Free"), ("l_FontDesc", "l_DescSize", "FreeMem") })
                    {
                        string allocation = $"{destination} = global::FireURQ.Runtime.DelphiText.SetStringLength({destination}, checked((int)({length})));";
                        string move = $"global::FireURQ.Runtime.DelphiSystem.Move(ref l_Temp, ref {destination}[(1) - 1], checked((int)({length})));";
                        translated = translated.Replace(allocation, "try {")
                            .Replace(move, $"{destination} = global::FireURQ.Runtime.D2dResourceData.DecodeText(l_Temp, {length}); }}")
                            .Replace(release + "(l_Temp);", "finally { " + release + "(l_Temp); }");
                    }
                }
                if (input.Unit.Name == "d2dTexture" && function.Name == "IsOrphan")
                    translated = translated.Split('\n')[0].TrimEnd() + " => f_DXTexture == null || Marshal.Release(Marshal.GetIUnknownForObject(f_DXTexture)) == 1;";
                if (input.Unit.Name == "d2dClasses" && group.Key == "Td2dProtoObjectPrim")
                {
                    translated = function.Name switch
                    {
                        "NewInstance" => "static TObject NewInstance() => new Td2dProtoObjectPrim();",
                        "Use" => "IntPtr Use() { lock (this) { if (!objectHandle.IsAllocated) objectHandle = GCHandle.Alloc(this); _AddRef(); return GCHandle.ToIntPtr(objectHandle); } }",
                        "_AddRef" => "int _AddRef() => System.Threading.Interlocked.Increment(ref f_RefCount);",
                        "QueryInterface" => """
int QueryInterface(in Guid IID, out object Obj)
{
    Guid requested = IID;
    if (requested == new Guid("00000000-0000-0000-C000-000000000046") ||
        GetType().GetInterfaces().Any(t => Attribute.IsDefined(t, typeof(GuidAttribute)) && t.GUID == requested))
    {
        Obj = this;
        _AddRef();
        return 0;
    }
    Obj = null!;
    return unchecked((int)0x80004002);
}
""",
                        "FreeInstance" => translated.Replace("base.FreeInstance();", "lock (this) { if (objectHandle.IsAllocated) objectHandle.Free(); }\n        base.FreeInstance();"),
                        _ => translated
                    };
                }
                if (input.Unit.Name == "f2Skins" && group.Key == "Tf2Skin" && function.Name == "Create")
                    translated = translated.Replace("Fail();", "throw new SkinCreationFailedException();");
                if (function.IsClassMethod && function.Name == "Make" &&
                    ((input.Unit.Name == "d2dSimplePicture" && group.Key == "Td2dSimplePicture") ||
                     (input.Unit.Name == "f2PicturePool" && group.Key == "Tf2PicturePool") ||
                     (input.Unit.Name == "d2dTexture" && group.Key == "Td2dTexture")))
                {
                    string local = group.Key switch { "Td2dSimplePicture" => "l_Pic", "Td2dTexture" => "l_Tex", _ => "l_PP" };
                    // Returning the interface retains it before the Pascal finally releases the local owner.
                    translated = "static " + translated.Replace(group.Key + ".Create;", "new " + group.Key + "();")
                        .Replace($"result = {local};", $"((IInterface){local})._AddRef();\n        result = {local};");
                }
                if (input.Unit.Name.Equals("SimpleXML", StringComparison.OrdinalIgnoreCase) &&
                    group.Key == "TXmlDocument" && function.Name == "Get_XML")
                    translated = translated.Split('\n')[0].TrimEnd() + " => GetChilds().Get_XML();";
                if (input.Unit.Name.Equals("SimpleXML", StringComparison.OrdinalIgnoreCase) &&
                    group.Key == "TXmlNameTable" && function.Name == "GetID" && function.Parameters.Count == 1)
                {
                    // The Pascal pointer aliases a resizable array slot in FHashTable.
                    translated = translated.Split('\n')[0].TrimEnd() +
                        " => SimpleXmlNames.GetID(aName, ref FNames, FHashTable, SimpleXmlBinaryEncoding.Ansi);";
                }
                if (input.Unit.Name.Equals("d2dZipPack", StringComparison.OrdinalIgnoreCase) && group.Key == "Td2dZipPack")
                {
                    string? expression = function.Name switch
                    {
                        "LoadFromStream" => "Files = ZipPackInput.ReadDirectory(ZipFileStream)",
                        "Make" when function.IsClassMethod => "__New_Create<Td2dZipPack>(aFilename.ToSystemText(), 0)",
                        "Extract" => "ZipPackInput.Extract(f_PackFileName, Files[I], ref aBuffer, aSize)",
                        "IndexOf" => "ZipPackInput.IndexOf(Files, aFileName)",
                        "Find" => "ZipPackInput.Find(Files, aWildCard, aFrom)",
                        _ => null
                    };
                    if (function.IsClassMethod && function.Name == "Make")
                        translated = "static " + translated;
                    if (expression is not null)
                        translated = translated.Split('\n')[0].TrimEnd() + " => " + expression + ";";
                }
                if (input.SemanticModel.Name.Equals("furqContext", StringComparison.OrdinalIgnoreCase) &&
                    group.Key.Equals("TFURQCode", StringComparison.OrdinalIgnoreCase) &&
                    function.Name.Equals("Load", StringComparison.OrdinalIgnoreCase) &&
                    function.Parameters.Count == 2 &&
                    function.Parameters[1].Type.Equals("TFURQCodeLoadProc", StringComparison.OrdinalIgnoreCase))
                {
                    translated = AdaptQuestLoader(translated);
                }

                builder.Append(IndentAndModifySignature(
                    translated, GetInstanceImplementationPrefix(function), 1));
                builder.AppendLine();
                translatedCount++;
            }

            builder.AppendLine("}");
            builder.AppendLine();
        }

        return translatedCount;
    }

    private static string AdaptQuestLoader(string source)
    {
        // Delphi string offsets are one-based, and Delete mutates its argument.
        return source
            .Replace("uint l_Pos = default!;", "int l_Pos = default!;")
            .Replace("uint l_Pos2 = default!;", "int l_Pos2 = default!;")
            .Replace("l_Pos = Pos(\"*/\", l_Str);", "l_Pos = l_Str.IndexOf(\"*/\", StringComparison.Ordinal) + 1;")
            .Replace("l_Pos = Pos(\"/*\", l_Str);", "l_Pos = l_Str.IndexOf(\"/*\", StringComparison.Ordinal) + 1;")
            .Replace("l_Pos = Pos(\";\", aList[I]);", "l_Pos = aList[I].IndexOf(';') + 1;")
            .Replace("PosEx(\"*/\", l_Str, (l_Pos + 2))", "(l_Str.IndexOf(\"*/\", l_Pos + 1, StringComparison.Ordinal) + 1)")
            .Replace("Delete(l_Str, 1, (l_Pos + 1));", "l_Str = l_Str[(l_Pos + 1)..];")
            .Replace("Delete(l_Str, l_Pos, ((l_Pos2 - l_Pos) + 2));", "l_Str = l_Str.Remove(l_Pos - 1, l_Pos2 - l_Pos + 2);")
            .Replace("Delete(l_Str, l_Pos, MaxInt);", "l_Str = l_Str[..(l_Pos - 1)];")
            .Replace("Copy(aList[I], 1, (l_Pos - 1))", "aList[I][..(l_Pos - 1)]")
            .Replace("Pred(aList.Count)", "(aList.Count - 1)")
            .Replace("Pred(f_Source.Count)", "(f_Source.Count - 1)")
            .Replace("Pred(l_Buf.Count)", "(l_Buf.Count - 1)")
            .Replace("Pred(l_Includes.Count)", "(l_Includes.Count - 1)")
            .Replace("AnsiReplaceStr(f_Source[I], '\\t', \"    \")", "f_Source[I].Replace(\"\\t\", \"    \")")
            .Replace("Length(l_Str)", "l_Str.Length")
            .Replace("AnsiStartsStr(\":\", l_Str)", "l_Str.StartsWith(\":\", StringComparison.Ordinal)")
            .Replace("Delete(l_Str, 1, 1);", "l_Str = l_Str[1..];")
            .Replace("Trim(l_Str)", "l_Str.Trim()")
            .Replace("Trim(l_Buf[I])", "l_Buf[I].Trim()")
            .Replace("AnsiStartsText(c_sUsePrefix, l_Label)", "l_Label.StartsWith(c_sUsePrefix, StringComparison.OrdinalIgnoreCase)")
            .Replace("AnsiStartsText(c_sInclude, l_Str)", "l_Str.StartsWith(c_sInclude, StringComparison.OrdinalIgnoreCase)")
            .Replace("Copy(l_Label, 5, MaxInt)", "l_Label[Math.Min(4, l_Label.Length)..]")
            .Replace("Trim(Copy(l_Str, 10, MaxInt))", "l_Str[Math.Min(9, l_Str.Length)..].Trim()")
            .Replace("aLoadProc(aOneFileName)", "aLoadProc(aOneFilename)")
            .Replace("ExtractFilePath(__captured0_aFilename)", "System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(__captured0_aFilename))!")
            .Replace("ExtractFilePath(aOneFilename)", "System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(aOneFilename))!")
            .Replace("ExtractRelativePath(l_BasePath, aOneFilename)", "System.IO.Path.GetRelativePath(l_BasePath, aOneFilename)")
            .Replace("(l_Path + l_Includes[I])", "System.IO.Path.Combine(l_Path, l_Includes[I])");
    }

    private SemanticFunction NormalizeOverrideVisibility(
        SemanticFunction function,
        string ownerName,
        SemanticUnit unit)
    {
        if (_resolver is null || function.IsClassMethod ||
            !function.Modifiers.Contains(
                "override", StringComparer.OrdinalIgnoreCase))
            return function;

        SemanticClass? owner = unit.Classes.FirstOrDefault(item =>
            item.Name.Equals(ownerName, StringComparison.OrdinalIgnoreCase));
        string? baseName = owner?.BaseType;
        string context = unit.Name;
        string? visibility = null;
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (!string.IsNullOrWhiteSpace(baseName))
        {
            TypeResolution resolution = _resolver.Resolve(baseName, context);
            if (!resolution.IsResolved || resolution.IsPointer)
                break;

            string declaringUnit = resolution.DeclaringUnitName ?? context;
            SemanticUnit? baseUnit = _units.FirstOrDefault(item =>
                item.Name.Equals(declaringUnit, StringComparison.OrdinalIgnoreCase));
            if (baseUnit is null)
                break;

            string resolvedName = resolution.ResolvedName;
            int separator = resolvedName.LastIndexOf('.');
            if (separator >= 0)
                resolvedName = resolvedName[(separator + 1)..];

            SemanticClass? baseClass = baseUnit.Classes.FirstOrDefault(item =>
                item.Name.Equals(resolvedName, StringComparison.OrdinalIgnoreCase));
            if (baseClass is null ||
                !visited.Add(baseUnit.Name + "." + baseClass.Name))
                break;

            var candidates = baseClass.Members.Where(member =>
                member.Kind == SemanticMemberKind.Method &&
                !member.IsClassMethod &&
                member.Name.Equals(function.Name, StringComparison.OrdinalIgnoreCase) &&
                SameParameterSignature(
                    member.Parameters, baseUnit.Name,
                    function.Parameters, unit.Name)).ToList();

            if (candidates.Count > 1)
                break;

            if (candidates.Count == 1)
            {
                SemanticMember member = candidates[0];
                bool Has(string modifier) => member.Modifiers.Contains(
                    modifier, StringComparer.OrdinalIgnoreCase);

                if (!Has("virtual") && !Has("dynamic") &&
                    !Has("abstract") && !Has("override"))
                    break;

                visibility = member.Visibility;
                if (!Has("override"))
                    break;
            }

            baseName = baseClass.BaseType;
            context = baseUnit.Name;
        }

        return visibility is null
            ? function
            : function with { Visibility = visibility };
    }

    private bool SameParameterSignature(
        IReadOnlyList<SemanticParameter> left,
        string leftUnit,
        IReadOnlyList<SemanticParameter> right,
        string rightUnit)
    {
        if (left.Count != right.Count)
            return false;

        for (int index = 0; index < left.Count; index++)
        {
            if (!left[index].Kind.Equals(
                    right[index].Kind, StringComparison.OrdinalIgnoreCase) ||
                !CSharpTypeMapper.Map(left[index].Type, _resolver, leftUnit).Equals(
                    CSharpTypeMapper.Map(right[index].Type, _resolver, rightUnit),
                    StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private static string GetInstanceImplementationPrefix(SemanticFunction function)
    {
        // Delphi class-method dispatch requires separate handling.
        if (function.IsClassMethod)
            return "public ";

        string visibility = CSharpDeclarationTranslator.MapVisibility(function.Visibility);

        bool Has(string modifier) => function.Modifiers.Contains(
            modifier, StringComparer.OrdinalIgnoreCase);

        if (visibility == "private " &&
            (Has("virtual") || Has("dynamic") ||
             Has("override") || Has("abstract")))
            visibility = "protected ";

        if (Has("override"))
            return visibility + "override ";

        if (Has("virtual") || Has("dynamic"))
            return visibility + "virtual ";

        if (Has("reintroduce"))
            return visibility + "new ";

        return visibility;
    }
    private static string IndentAndModifySignature(
        string translated,
        string modifier,
        int indent)
    {
        string[] lines = translated.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        if (lines.Length > 0 && !string.IsNullOrWhiteSpace(lines[0]))
            lines[0] = modifier + lines[0];

        string prefix = new string(' ', indent * 4);
        return string.Join(
            Environment.NewLine,
            lines.Select(line => prefix + line));
    }

    private static string GetOwnerName(string qualifiedName)
    {
        int separator = qualifiedName.LastIndexOf('.');
        return separator > 0 ? qualifiedName[..separator] : qualifiedName;
    }

    private static SemanticFunction? MatchFunction(
        DelphiUnit unit,
        BodyTokenAnalyzer.BodyInfo body,
        SemanticUnit semanticUnit)
    {
        return FunctionImplementationMatcher.Match(unit, body, semanticUnit);
    }

    private static int CountTodos(string text)
    {
        return text.Split('\r', '\n').Count(line =>
            line.Contains("TODO:", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record ProjectTranslationInput(
    string RootPath,
    string FilePath,
    DelphiUnit Unit,
    SemanticUnit SemanticModel,
    IReadOnlyList<(
        BodyTokenAnalyzer.BodyInfo Body,
        BehaviorAnalyzer.BehaviorInfo Behavior)> Bodies
);
