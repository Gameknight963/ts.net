export {};
function create() {return {total:0, add(value:number):void {this.total+=value;}};}
type Target=ReturnType<typeof create>;
function send(target:Target,value:number):void {target.add(value);}
function work(observe:boolean,replace:boolean):number {
    const target=create();
    if(replace) target.add=function(value:number):void {this.total+=value*2;};
    if(observe) {const method=target.add;console.log('method identity',method===target.add);}
    for(let i=0;i<100000;i++) send(target,i);
    return target.total;
}
console.log(work(false,false));
console.log(work(true,false));
console.log(work(false,true));
