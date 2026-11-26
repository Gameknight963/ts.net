export {};
let effects='';
function choose(value:any):number {
    let total=0;
    switch(value) {
        case 'a':total=1;
        case 'b':total+=2;break;
        default:total=10;
        case 'last':total+=4;
        case 'a':total+=100;
    }
    return total;
}
console.log(choose('a'),choose('b'),choose('last'),choose('missing'),choose(0),choose(null),choose(undefined));
function unicode(value:string):number {
    switch(value){case '\uD800':return 1;case '\uDC00':return 2;case '\uFFFD':return 3;case 'a\0b':return 4;case '"\\':return 5;default:return 6;}
}
console.log(unicode('\uD800'),unicode('\uDC00'),unicode('\uFFFD'),unicode('a\0b'),unicode('"\\'),unicode('other'));
function mark(value:string):string{effects+=value;return value;}
function computed(value:string):number {
    switch(mark(value)){case mark('a'):return 1;default:return 9;case mark('b'):return 2;}
}
console.log(computed('b'),effects);
function mixed(value:any):number{switch(value){case '1':return 1;case 1:return 2;case null:return 3;default:return 4;}}
console.log(mixed('1'),mixed(1),mixed(null),mixed(undefined));
function cleanup(value:string):number{try{switch(value){case 'x':throw 'caught';default:return 1;}}catch{return 2;}finally{effects+='F';}}
console.log(cleanup('x'),cleanup('y'),effects);
let count=0;
for(let i=0;i<4;i++){switch(i===1?'skip':i===2?'break':'other'){case 'skip':continue;case 'break':break;default:count+=i;}count+=10;}
console.log(count);
