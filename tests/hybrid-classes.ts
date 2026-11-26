export {};
class Counter {
    constructor(public value:number){}
    next(key:string):number{switch(key){case 'up':return ++this.value;case 'down':return --this.value;default:return this.value;}}
}
const counter=new Counter(3);
const callbacks:(()=>number)[]=[];
for(let i=0;i<3;i++)callbacks.push(()=>counter.next(i===1?'down':'up'));
console.log(callbacks[0](),callbacks[1](),callbacks[2](),counter.value);
