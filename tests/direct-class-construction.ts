class Entry {
    value=0; name="initial"; active=false;
    constructor(value:number,name:string,active:boolean){this.value=value;this.name=name;this.active=active;}
}
function show(value:Entry):void {
    console.log(value.value,value.name,value.active,Object.keys(value).join(","),Object.getPrototypeOf(value)===Entry.prototype,value instanceof Entry);
    console.log(Object.hasOwn(value,"value"),Object.hasOwn(value,"name"),Object.hasOwn(value,"active"));
}
show(new Entry(3,"three",true));
show(new Entry(undefined as unknown as number,undefined as unknown as string,undefined as unknown as boolean));
show(new Entry(4,null as unknown as string,false));
let effects="";
function number():number {effects+="N";return 5;}
function text():string {effects+="S";return "five";}
function boolean():boolean {effects+="B";return true;}
show(new Entry(number(),text(),boolean()));console.log("arguments",effects);
function failing():string {effects+="X";throw new Error("argument");}
effects="";try{new Entry(number(),failing(),boolean());}catch(error){console.log((error as Error).message,effects);}
class Empty {value=7;name="empty";active=true;}
const empty=new Empty();console.log(empty.value,empty.name,empty.active,Object.keys(empty).join(","),empty instanceof Empty);
class ParameterFields {constructor(public value:number,public name:string,public active:boolean){}}
const parameters=new ParameterFields(8,"parameters",true);console.log(parameters.value,parameters.name,parameters.active,Object.keys(parameters).join(","));
class Defaults {value=0;name="";constructor(value=9,name="default"){this.value=value;this.name=name;}}
const defaults=new Defaults();console.log(defaults.value,defaults.name,Object.keys(defaults).join(","));
const supplied=new Defaults(undefined,"explicit");console.log(supplied.value,supplied.name);
function local(value:number):any {class Local {value=0;constructor(value:number){this.value=value;}}return {item:new Local(value),type:Local};}
const first=local(10),second=local(11);console.log(first.item.value,second.item.value,first.item instanceof first.type,first.item instanceof second.type,second.item instanceof second.type);
class Repeated {value=0;constructor(first:number,second:number){this.value=first;this.value=second;}}
console.log(new Repeated(12,13).value);
const changed=new Entry(14,"changed",true);delete (changed as any).name;console.log(changed.name,Object.keys(changed).join(","));
Object.defineProperty(changed,"value",{get(){return 15;},configurable:true});console.log(changed.value);
Object.defineProperty(Entry.prototype,"name",{set(_value:string){throw new Error("inherited setter");},configurable:true});
show(new Entry(16,"own",false));delete (Entry.prototype as any).name;
function before(count:number):Entry[]{const values:Late[]=[];for(let i=0;i<count;i++)values.push(new Late(i));return values as any;}
console.log("empty before",before(0).length);try{before(1);}catch(error){console.log("tdz",(error as Error).name);}
class Late {value=0;constructor(value:number){this.value=value;}}
console.log((before(1)[0] as any).value);

class ScalarEntry {
    value = 0;
    label = 'entry';
    active = true;
    constructor(value: number) {this.value = value;}
}
let scalarArgumentCalls = 0;
function scalarArgument(value: number): number {scalarArgumentCalls++; return value;}
const scalarA = new ScalarEntry(scalarArgument(-0));
const scalarB = new ScalarEntry(scalarArgument(2));
const scalarMissing = new ScalarEntry(scalarArgument(undefined as unknown as number));
console.log('scalar instances', scalarA !== scalarB, Object.is(scalarA.value, -0), scalarB.value,
    scalarMissing.value === undefined, Object.hasOwn(scalarMissing, 'value'), scalarArgumentCalls);
console.log('scalar layout', Object.keys(scalarB).join(','), Object.getPrototypeOf(scalarB) === ScalarEntry.prototype,
    scalarB.constructor === ScalarEntry, scalarB instanceof ScalarEntry);
Object.defineProperty(ScalarEntry.prototype, 'value', {set() {throw new Error('inherited setter');}});
console.log('own field', new ScalarEntry(scalarArgument(3)).value, scalarArgumentCalls);
class ScalarText {
    text = '';
    constructor(text: string) {this.text = text;}
}
console.log('string scalar', new ScalarText('typed').text, new ScalarText(null as unknown as string).text === null);
class ScalarDerived extends ScalarEntry {}
const redirected = Reflect.construct(ScalarEntry, [4], ScalarDerived);
console.log('redirected constructor', redirected.value, redirected instanceof ScalarDerived);

class DeferredRow {
    quantity = 0;
    constantText = 'constant';
    constantSwitch = true;
    constructor(quantity: number) {this.quantity = quantity;}
}
class DifferentDefaults {
    quantity = 0;
    constantText = 'other';
    constantSwitch = false;
    constructor(quantity: number) {this.quantity = quantity;}
}
function sumDeferredRows(input: DeferredRow[]): number {
    const rows = input;
    let total = 0;
    for (let i = 0; i < rows.length; i++)
        total += rows[i].quantity + rows[i].constantText.length + (rows[i].constantSwitch ? 1 : 0);
    return total;
}
const deferred = new DeferredRow(7), differentDefaults = new DifferentDefaults(8);
console.log('deferred layout', deferred.constantText, differentDefaults.constantText,
    deferred.constantSwitch, differentDefaults.constantSwitch, sumDeferredRows([deferred, differentDefaults]),
    Object.keys(deferred).join(','));
const changedDefaults = new DeferredRow(9);
Reflect.set(changedDefaults, 'constantText', undefined);
console.log('deferred undefined', Object.hasOwn(changedDefaults, 'constantText'), changedDefaults.constantText === undefined);
Reflect.set(changedDefaults, 'constantText', 'constant');
Reflect.set(changedDefaults, 'constantSwitch', false);
console.log('deferred materialized', sumDeferredRows([deferred, changedDefaults]), deferred.constantSwitch);
Reflect.set(changedDefaults, 'constantText', null);
console.log('deferred null', changedDefaults.constantText === null);
let deferredReads = 0;
Object.defineProperty(changedDefaults, 'constantText', {get() {deferredReads++; return 'getter';}});
console.log('deferred accessor', sumDeferredRows([deferred, changedDefaults]), deferredReads);
class EmptyDefault {emptyText = ''; offSwitch = false;}
class SurrogateDefault {unpairedText = '\uD800';}
const emptyDefault = new EmptyDefault(), surrogateDefault = new SurrogateDefault();
console.log('deferred literal edges', emptyDefault.emptyText === '', emptyDefault.offSwitch === false,
    surrogateDefault.unpairedText.length, surrogateDefault.unpairedText.charCodeAt(0),
    Object.hasOwn(surrogateDefault, 'unpairedText'));
