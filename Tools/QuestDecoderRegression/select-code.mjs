// Isolate the translated source loader while unrelated interpreter units still fail to build.
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
const [root, output] = process.argv.slice(2);
const unit = readFileSync(join(root, 'fireurq-master/furqContext.cs'), 'utf8');
const md5 = readFileSync(join(root, 'fireurq-master/MD5.cs'), 'utf8');
const base = readFileSync(join(root, 'fireurq-master/furqBase.cs'), 'utf8');
const expr = readFileSync(join(root, 'fireurq-master/furqExprEval.cs'), 'utf8');
const types = readFileSync(join(root, 'fireurq-master/furqTypes.cs'), 'utf8');
function select(text, pattern, count) {
    const items = text.match(pattern);
    if (items?.length !== count) throw Error('Missing generated declaration: ' + pattern);
    return items.join('\n');
}
writeFileSync(output, [
    'using System.Runtime.InteropServices;', 'using FireURQ.Runtime;',
    'using static FireURQ.Runtime.DelphiJclStringLists;', 'using static FireURQ.Runtime.TDuplicates;',
    'using static LexerConstants;', 'using static TfurqToken;', 'using static FireURQ.Runtime.DelphiVariants;',
    'using static furqContextModule;', 'using static FireURQ.Runtime.DelphiText;',
    select(unit, /^public delegate string TFURQCodeLoadProc[^\n]+/gm, 1),
    select(unit, /^public (?:partial class TFURQCode(?:Point)?\b|interface IFURQCodePoint\b)[^\n]*\n\{[\s\S]*?^\}/gm, 5),
    select(md5, /^\[StructLayout\([^\n]+\)\]\npublic unsafe struct TMD5Digest\b[\s\S]*?^\}/gm, 1),
    'public static class furqContextModule {',
    select(unit, /^    public const string c_s(?:UsePrefix|Include|End|CountPrefix|IdispPrefix) = [^\n]+/gm, 5), '}',
    select(expr, /^public (?:enum TfurqToken|struct TKeywordRec|partial class TfurqLexer\b[^\n]*)\n\{[\s\S]*?^\}/gm, 4),
    'internal static class LexerConstants {',
    select(expr, /^    public (?:const int (?:ki_\w+|cMaxKeywordIdx|cMaxIdentifierLen)|static readonly (?:TKeywordRec\[\] cKeywordArray|HashSet<char> cWhitespaces)) = [^\n]+/gm, 10),
    select(types, /^    public static readonly HashSet<char> cIdent(?:Start|Mid)Set = [^\n]+/gm, 2), '}',
    'internal partial class MediaFixture {',
    select(base, /^    internal void Handle(?:Music|Play)\([^\n]+\n    \{[\s\S]*?^    \}/gm, 2), '}',
    'internal partial class InventoryFixture {',
    select(unit, /^    public string (?:FormatNumber|GetInventoryString)\([^\n]+\n    \{[\s\S]*?^    \}/gm, 2), '}'
].join('\n'));
