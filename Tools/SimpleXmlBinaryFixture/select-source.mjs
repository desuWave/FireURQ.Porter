// Compile the translated token stack in isolation while other SimpleXML classes are being ported.
import { readFileSync, writeFileSync } from 'node:fs';
const [source, output] = process.argv.slice(2);
const unit = readFileSync(source, 'utf8');
const parts = [...unit.matchAll(/^public (?:abstract )?partial class TXmlSource\b[^\n]*\n\{[\s\S]*?^\}/gm)].map(match => match[0]);
if (parts.length !== 2) throw Error('Expected TXmlSource declaration and implementation');
const methods = ['Create', 'NewToken', 'DropToken', 'AppendTokenChar', 'AppendTokenText', 'Destroy'].map(name => {
    const method = parts[1].match(new RegExp('^    public (?:override )?void ' + name + '\\([^)]*\\)\\s*\\n    \\{[\\s\\S]*?^    \\}', 'm'));
    if (!method) throw Error('Missing generated TXmlSource.' + name);
    return method[0];
});
const codecs = unit.match(/^    public static (?:string|void) (?:BinToBase64|Base64ToBin|OctetToChars|CharsToOctet)\([^\n]+ => [^\n]+;$/gm);
const indent = unit.match(/^    public static (?:string DefaultIndentText|int FGetXMLIntend|string GetIndentStr\(\)).*;$/gm);
if (indent?.length !== 3) throw Error('Missing generated XML indentation members');
if (codecs?.length !== 4) throw Error('Missing generated Base64 methods');
writeFileSync(output, [
    'using FireURQ.Runtime;', 'using static FireURQ.Runtime.DelphiSystem;', parts[0],
    'public partial class TXmlSource {', ...methods, '}',
    'internal static class SimpleXMLModule { internal const string SSimpleXmlError12 = "Decimal integer expected", SSimpleXmlError13 = "Hex integer expected", SSimpleXmlError17 = "Expected %s", SimpleXmlError22 = "Expected %s";', ...codecs, ...indent, '}'
].join('\n'));

// Include the generated leaf-node attribute methods and the actual attribute layout.
// The child-list boundary fails loudly if this leaf-only probe reaches it.
const nodeBody = unit.match(/^public partial class TXmlNode\n\{[\s\S]*?^\}/m)?.[0];
const record = unit.match(/^public struct TXmlAttrData\n\{[\s\S]*?^\}/m)?.[0];
if (!nodeBody || !record) throw Error('Missing XML node or attribute layout');
const signatures = [
    'FindAttrData(int', 'SetVarAttr(int', 'RemoveAttr(int', 'RemoveAllAttrs()',
    'GetBoolAttr(int', 'GetIntAttr(int', 'GetVarAttr(int', 'LoadBinXml(', 'SaveBinXml('
];
const nodeMethods = nodeBody.match(/^    (?:internal|protected internal) [^\n]+\n    \{[\s\S]*?^    \}/gm);
const selected = signatures.map(signature => {
    const method = nodeMethods.find(text => text.split('\n')[0].includes(' ' + signature));
    if (!method) throw Error('Missing attribute method ' + signature);
    return method;
});
const fields = ['FAttrCount', 'FAttrs'].map(name => {
    const field = unit.match(new RegExp('^    internal [^\\n;]+ ' + name + ';$', 'm'));
    if (!field) throw Error('Missing attribute field ' + name);
    return field[0];
});
writeFileSync(output, [
    '', record, 'public class AttributeNodeProbe {', ...fields, ...selected,
    'internal ChildListProbe FChilds; internal object FNames;',
    'internal ChildListProbe GetChilds() => throw new InvalidOperationException();', '}',
    'internal class ChildListProbe { internal int FCount;',
    'internal void LoadBinXml(TBinXmlReader reader, int count, object names) => throw new InvalidOperationException();',
    'internal void SaveBinXml(TBinXmlWriter writer) => throw new InvalidOperationException(); }'
].join('\n'), { flag: 'a' });
