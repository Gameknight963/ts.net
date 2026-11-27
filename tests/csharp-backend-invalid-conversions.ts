export {};
function report(name:string,action:()=>void){try{action();console.log(name,'missed');}catch(error){console.log(name,error instanceof TypeError);}}
report('shape',()=>{const value:unknown={};const typed=value as {required:number};console.log(typed);});
report('array',()=>{const value:unknown={0:1,length:1};const typed=value as number[];console.log(typed);});
report('number',()=>{const value:unknown='text';const typed=value as number;console.log(typed);});
report('nested',()=>{const value:unknown={child:{}};const typed=value as {child:{required:number}};console.log(typed.child);});
function use(value:{required:number}){console.log(value.required);}
report('argument',()=>{const value:any={};use(value);});
function returned():{required:number}{const value:any={};return value;}
report('return',()=>{console.log(returned());});
report('literal',()=>{console.log({} as {required:number});});
report('rest missing',()=>{let value:any;({...value}={});console.log(value as {required:number});});
report('origin incompatible',()=>{const {a,...rest}={a:1,b:2};const raw:unknown=rest;console.log(raw as {required:number});});
report('origin value',()=>{const value={required:1};(value as any).required='bad';console.log(value.required+1);});
let conversionOrder='';
class CheckedMethod {
    field=(conversionOrder+='F',1);
    constructor(value:{required:number}){conversionOrder+='B';}
    read(value:{required:number}){return value.required;}
}
function badArgument():any{conversionOrder+='A';return {};}
report('constructor argument',()=>{new CheckedMethod(badArgument());});
console.log('constructor check order',conversionOrder);
const checked=new CheckedMethod({required:1});conversionOrder='';
report('method argument',()=>{(checked.read as any)(badArgument(),(conversionOrder+='E',2));});
console.log('method check order',conversionOrder);
class CheckedFields {
    n=1;flag=true;text='ok';
    number(){return this.n;}
    boolean(){return this.flag;}
    string(){return this.text;}
}
report('class number',()=>{const value=new CheckedFields();(value as any).n='bad';console.log(value.number());});
report('class boolean',()=>{const value=new CheckedFields();(value as any).flag='bad';console.log(value.boolean());});
report('class string',()=>{const value=new CheckedFields();(value as any).text=42;console.log(value.string());});
let mutationArgument:any=Object.create(null);mutationArgument.required=1;
class CheckedMutation {
    field=(Reflect.deleteProperty(mutationArgument,'required'),1);
    constructor(value:{required:number}){}
}
report('constructor mutation',()=>{new CheckedMutation(mutationArgument);});
function fieldFailure():number{throw 'field first';}
class CheckedFieldFailure {field=fieldFailure();constructor(value:{required:number}){}}
try{new CheckedFieldFailure({} as any);}catch(error){console.log('field before check',error==='field first');}
