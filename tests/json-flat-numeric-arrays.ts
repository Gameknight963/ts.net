export {};
const tokens = ['0', '-0', '1', '-1', '999999999999999', '9007199254740993',
    '18446744073709551616', '1.25', '-0.0', '1e400', '-1e400', '1e-4000', '-1e-4000', '5e-324'];
const values: string[] = [];
for (let i = 0; i < 1024; i++) values.push(tokens[i % tokens.length]);
const text = '[ \r\n' + values.join(' ,\t') + ' \n]';
const parsed = JSON.parse(text);
console.log('length', parsed.length, Object.keys(parsed).length);
for (let i = 0; i < tokens.length; i++) console.log('value', i, parsed[i], 1 / parsed[i]);
console.log('nested', JSON.parse('{"a":' + text + ',"b":[' + text + ',7]}').b[0].length);
let visits = 0;
const revived = JSON.parse(text, (key, value) => { visits++; return key === '5' ? undefined : value; });
console.log('reviver', visits, revived.length, Object.prototype.hasOwnProperty.call(revived, '5'));
for (const invalid of ['-', '+1', '01', '-01', '1.', '1e', '1e+', '1ee2', '--1', '1-2', '1.2.3', '0x1', 'NaN', 'Infinity']) {
    for (const index of [0, 512, 1023]) {
        const invalidTokens = values.slice(); invalidTokens[index] = invalid;
        try { JSON.parse('[' + invalidTokens.join(',') + ']'); console.log('unexpected', invalid, index); }
        catch (error) { console.log('invalid', invalid, index, (error as Error).name); }
    }
}
for (const invalid of ['[' + values.join(',') + ',]', '[' + values.join(',') + ',,1]',
    '[' + values.join(',') + ' 1]', '[' + values.join(',')]) {
    try { JSON.parse(invalid); console.log('unexpected separator'); }
    catch (error) { console.log('separator', (error as Error).name); }
}
const overLimit = new Array(65537).fill('1');
console.log('count fallback', JSON.parse('[' + overLimit.join(',') + ']').length);
const mixed = values.slice(); mixed[500] = 'null';
console.log('mixed fallback', JSON.parse('[' + mixed.join(',') + ']')[500]);
