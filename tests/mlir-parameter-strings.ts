export {};
function text(value="hello"):string{return value;}
console.log(text()); console.log(text(undefined)); console.log(text("")); console.log(text("other"));
function nullable(value:string|null="hello"):string|null{return value;}
console.log(nullable(null)); console.log(nullable());
function optional(value?:string):string|undefined{return value;}
console.log(optional()); console.log(optional(""));
function rest(...values:string[]):string[]{return values;}
console.log(rest("a","b").join(",")); console.log(rest(..."😀x").join("|"));
const empty:string[]=[];
console.log(rest(empty[99]+1)[0]); console.log(typeof rest(empty[99]+1)[0]);
function side():string{console.log("text default");return "chosen";}
function ordered(a=side(),b=a+"!"):string{return b;}
console.log(ordered()); console.log(ordered("provided"));
