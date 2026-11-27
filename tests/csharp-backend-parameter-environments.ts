export {};
function separate(a:any=1,read:()=>any=()=>a){var a:any=2;return read();}
function shared(a:any=1,read:()=>any=()=>a){a=2;return read();}
function unchanged(a:any=1,read:()=>any=()=>a){var a:any;return read();}
function later(a:any=1,read:()=>any=()=>a,last=(a=3)){var a:any=2;return read();}
function body(a:any=1,read:()=>any=()=>a){var a:any=2;return {parameter:read,body:()=>a};}
function simple(a:any){const read=()=>a;var a:any=2;return read();}
console.log(separate(),shared(),unchanged(),later(),simple(1));
const scopes=body();console.log(scopes.parameter(),scopes.body());
function rest(a:any=1,read:()=>any=()=>values,...values:any[]){var values:any[]=[9];return read().join(',');}
console.log(rest(undefined,undefined,3,4));
function sharedPattern([a]=[1],read=()=>a){a=2;return read();}
function separatePattern([a]=[1],read=()=>a){var a=2;return read();}
function unchangedPattern([a]=[1],read=()=>a){var a:number;return read();}
console.log(sharedPattern(),separatePattern(),unchangedPattern());
