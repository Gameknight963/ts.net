export {};
let effects='';
function mark(value: string): string {effects+=value;return value;}
function dispatch(key: string): number {
    switch(mark(key)) {
        case mark('a'): return 1;
        default: return 9;
        case mark('b'): return 2;
    }
}
console.log(dispatch('a'),effects);effects='';
console.log(dispatch('b'),effects);effects='';
console.log(dispatch('z'),effects);
function numeric(value: number): number {
    switch(value) {case 1: return 3;case 1:return 99;case NaN:return 100;default:return 7;}
}
console.log(numeric(1),numeric(NaN),numeric(2));
function primitive(value:number|undefined):number {
    switch(value){case 0:return 4;case 1:return 5;default:return 6;}
}
function boolean(value:boolean|undefined):number {
    switch(value){case true:return 1;case false:return 2;default:return 3;}
}
console.log(primitive(0),primitive(1),primitive(undefined),primitive(NaN));
console.log(boolean(true),boolean(false),boolean(undefined));
let total=0;
for(let i=0;i<5;i++) {
    switch(i) {case 1:continue;case 3:break;default:total+=i;}
    total+=10;
}
console.log(total);
for(let i=0;i<2;i++) {
    switch(i) {
        case 0:
            let local=1;
            console.log('local',local);
            break;
        case 1:
            // @ts-expect-error Each switch execution has a fresh lexical scope.
            try {console.log(local);} catch {console.log('switch TDZ');}
    }
}
