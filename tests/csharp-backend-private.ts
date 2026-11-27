export {};
class Counter {
    snapshot=this.presence();
    #value=1;
    accessor #auto=4;
    #method(){return this.#value*2;}
    get #access(){return this.#value;}
    set #access(value:number){this.#value=value;}
    presence(){return ''+(#value in this)+','+(#auto in this)+','+(#method in this);}
    next(){return this.#value++;}
    call(){return this.#method();}
    update(value:number){this.#access=value;return ++this.#auto+this.#access;}
    static read(value:any){return value.#value;}
    static has(value:any){return #value in value;}
}
const first=new Counter(),second=new Counter();
console.log(first.snapshot,first.next(),first.call(),first.update(8),Counter.read(second),Counter.has({}));
for(const target of [{},3]){try{console.log(Counter.read(target));}catch{console.log('bad read');}}
try{console.log(Counter.has(3));}catch{console.log('bad in');}
const proxy=new Proxy(first,{});try{console.log(proxy.call());}catch{console.log('proxy brand');}
class Static {static #value=3;static read(){return this.#value;}}
class Derived extends Static {}
console.log(Static.read());try{console.log(Derived.read());}catch{console.log('static brand');}
class Child extends Counter {#value=9;own(){return this.#value;}}
const child=new Child();console.log(child.own(),Counter.read(child));
function make(){return class {#value=2;read(other:any){return other.#value;}};}
const A=make(),B=make(),a=new A(),b=new B();console.log(a.read(a),b.read(b));try{a.read(b);}catch{console.log('definition brand');}
let effects='';
class Order {#value=1;assign(other:any){other.#value=(effects+='R',2);}add(other:any){other.#value+=(effects+='R',2);}}
const order=new Order();try{order.assign({});}catch{console.log(effects);}effects='';try{order.add({});}catch{console.log(effects);}
class Auto {accessor value=3;static accessor count=4;}
const auto=new Auto();auto.value++;console.log(auto.value,Auto.count,Object.hasOwn(auto,'value'),Object.keys(auto).join(','));
const fake=Object.create(Auto.prototype);try{console.log(fake.value);}catch{console.log('auto brand');}
const shared:any={};function Returning(this:any){return shared;}
class Stamped extends (Returning as any){#value=7;static read(value:any){return value.#value;}}
new Stamped();console.log(Stamped.read(shared));try{new Stamped();}catch{console.log('duplicate brand');}
