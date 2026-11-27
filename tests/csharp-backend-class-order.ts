export {};
let events='';
function key<T extends string>(value:T):T{events+=value;return value;}
function create(seed:number){return class Local {value=seed;read(){return this.value;}};}
const First=create(3),Second=create(8);
console.log(new First().read(),new Second().read(),First!==Second);
const fieldKey=key('field'),staticKey=key('static');
class Ordered {
    [fieldKey]=1;
    [key('method')](){return 2;}
    static [staticKey]=3;
    static {events+='S';}
    get value(){return this.field;}
    set value(value:number){this.field=value;}
}
console.log(events);
const ordered=new Ordered();ordered.value=7;console.log(ordered.value,(ordered as any).method(),Ordered.static);
console.log(Ordered.toString().includes('class Ordered'),Object.getOwnPropertyDescriptor(Ordered.prototype,'method')!.enumerable);
const record:any={x:1,y:10};let conversions=0;
const changingKey:any={toString:()=>++conversions===1?'x':'y'};
console.log(record[changingKey]++,conversions,record.x,record.y);
conversions=0;record.x=1;record.y=10;
console.log(record[changingKey]+=2,conversions,record.x,record.y);
events='';
const before:any={valueOf:()=>{events+='C';return 3;}};
const target:any={value:before};
function right():number{events+='R';Object.defineProperty(target,'value',{set:(value:any)=>{events+='S';},configurable:true});return 4;}
console.log(target.value+=right(),events);
class Base {constructor(public value:number){}read(){return this.value;}}
class Derived extends Base {constructor(value:number){super(value);}override read(){return super.read()+1;}}
console.log(new Derived(4).read(),new Derived(4) instanceof Base);
