export {};
class Literals {
    number=3;
    zero=-0;
    text='quote"\nline';
    flag=false;
    missingNumber!:number;
    missingString!:string;
    missingBoolean!:boolean;
}
const literal=new Literals();
console.log('literals',literal.number,1/literal.zero,Object.is(literal.zero,-0),JSON.stringify(literal.text),literal.flag);
console.log('undefined',literal.missingNumber,literal.missingString,literal.missingBoolean,Object.keys(literal).join(','));
literal.missingNumber=4;literal.missingString='defined';literal.missingBoolean=true;
console.log('defined',literal.missingNumber,literal.missingString,literal.missingBoolean);
const prototype:any=Literals.prototype;let setters=0;
Object.defineProperty(prototype,'number',{set(){setters++;},configurable:true});
const own=new Literals();console.log('own field',own.number,setters,Object.hasOwn(own,'number'));
Reflect.deleteProperty(prototype,'number');
class Wide {
    n0=0;n1=1;n2=2;n3=3;n4=4;n5=5;n6=6;n7=7;n8=8;n9=9;
    n10=10;n11=11;n12=12;n13=13;n14=14;n15=15;n16=16;n17=17;
    n18=18;n19=19;n20=20;n21=21;n22=22;n23=23;n24=24;n25=25;n26=26;n27=27;n28=28;
    tail='end';flag=true;missing!:number;
}
const wide=new Wide();
console.log('wide',wide.n15,wide.n16,wide.n17,wide.tail,wide.flag,wide.missing,Object.keys(wide).length);
console.log('wide copy',JSON.stringify({...wide}));
Reflect.deleteProperty(wide,'n16');console.log('wide delete',wide.n16,Object.hasOwn(wide,'n16'),wide.n17);
class Full {
    n0=0;n1=1;n2=2;n3=3;n4=4;n5=5;n6=6;n7=7;n8=8;n9=9;
    n10=10;n11=11;n12=12;n13=13;n14=14;n15=15;n16=16;n17=17;n18=18;n19=19;
    n20=20;n21=21;n22=22;n23=23;n24=24;n25=25;n26=26;n27=27;n28=28;n29=29;n30=30;n31=31;
}
const full=new Full();console.log('full',full.n0,full.n15,full.n16,full.n31,Object.keys(full).length);
let effects='';
function effect(){effects+='E';return 5;}
class WithEffect {first=1;second=effect();last=3;}
const effectValue=new WithEffect();console.log('effects',effects,effectValue.first,effectValue.second,effectValue.last);
class WithReference {number=1;ref={value:2};}
const reference=new WithReference();console.log('reference fallback',reference.number,reference.ref.value);
class Reordered {last!:number;constructor(public first:number){this.last=first+1;}}
console.log('order',JSON.stringify(new Reordered(6)));
class Child extends Literals {extra=7;}
const child=new Child();console.log('derived',child.number,1/child.zero,child.extra);
