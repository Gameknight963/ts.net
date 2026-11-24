export {};
export class Item {
    value = 0;
    tag = 'item';
    constructor(value: number) {this.value = value;}
}
export function write(item: Item, text: string): void {item.tag = text;}
export function createForWrite(): Item {return new Item(1);}
export class Parameter {
    tag = 'item';
    constructor(text: string) {this.tag = text;}
}
export class ParameterProperty {constructor(public tag: string = 'initial') {}}
export class Destructured {
    tag = 'item';
    constructor(input: {text: string}) {({text: this.tag} = input);}
}
const first = new Item(1);
write(first, 'changed');
console.log('named write', first.tag);
console.log('constructor writes', new Parameter('parameter').tag, new ParameterProperty('property').tag,
    new Destructured({text: 'destructured'}).tag);
for (first.tag of ['loop', 'last']) {}
console.log('loop target', first.tag);
