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
writeFileSync(output, [
    'using FireURQ.Runtime;', 'using static FireURQ.Runtime.DelphiSystem;', parts[0],
    'public partial class TXmlSource {', ...methods, '}',
    'internal static class SimpleXMLModule { internal const string SSimpleXmlError17 = "Expected %s", SimpleXmlError22 = "Expected %s"; }'
].join('\n'));
