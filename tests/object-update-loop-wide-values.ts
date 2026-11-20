export {};
function create() {return {p0:0,p1:1,p2:2,p3:3,p4:4,p5:5,p6:6,p7:7,p8:8,p9:9,p10:10,p11:11,p12:12,p13:13,p14:14,total:0, add(value:number):void {this.total+=value;}};}
type Target=ReturnType<typeof create>;
function send(target:Target,value:number):void {target.add(value);}
function work():number {const target=create();for(let i=0;i<100000;i++)send(target,i);return target.total;}
console.log(work());
