export {};
class StringAppendItem {
 name = '';
 constructor(name: string) {this.name = name;}
}
const constructorNames = ['first', 'second', 'third'];
let constructedStrings: StringAppendItem[] = [];
function buildStrings(count: number): StringAppendItem[] {
 constructedStrings = [];
 for (let i = 0; i < count; i++) constructedStrings.push(new StringAppendItem(constructorNames[i]));
 return constructedStrings;
}
console.log('string constructor append', buildStrings(2.5).map(item => item.name).join(','), buildStrings(0).length);
let constructorReads = 0;
Object.defineProperty(constructorNames, '1', {configurable: true, get() {
 constructorReads++;
 const firstName = constructedStrings[0].name;
 constructedStrings = [];
 return firstName + ' getter';
}});
console.log('string constructor getter', buildStrings(2).length, constructorReads, constructedStrings.length);
Object.defineProperty(constructorNames, '1', {configurable: true, writable: true, value: undefined});
console.log('string constructor missing argument', buildStrings(2)[1].name === undefined);
function lateStringAppend(count: number): void {
 for (let i = 0; i < count; i++) lateStringDestination.push(new StringAppendItem(constructorNames[i]));
}
lateStringAppend(0);
try {lateStringAppend(1);} catch (error) {console.log('string constructor destination tdz', error instanceof ReferenceError);}
let lateStringDestination: StringAppendItem[] = [];
lateStringAppend(1);
console.log('string constructor initialized destination', lateStringDestination[0].name);
