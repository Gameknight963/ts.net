export {};
function make():any[]{return JSON.parse('['+Array.from({length:64},()=>'{"a":1,"b":2,"c":3}').join(',')+']');}
function repeated(rows:any[]):number{let total=0;for(let pass=0;pass<3;pass++)for(let i=0;i<64;i++)total+=rows[i].a+rows[i].b+rows[i].c;return total;}
function alias(rows:any[]):number{let total=0;for(let pass=0;pass<3;pass++)for(let i=0;i<rows.length;i++){const row=rows[i];total+=row.a+row.b+row.c;}return total;}
let rows=make();
function globalSum():number{let total=0;for(let i=0;i<rows.length;i++)total+=rows[i].a+rows[i].b+rows[i].c;return total;}
console.log('numeric',repeated(rows),alias(rows),globalSum());
rows[63].a=true;rows[63].b=null;console.log('mixed',repeated(rows),alias(rows));
rows[63].a=1;rows[63].b=2;console.log('restored',repeated(rows),alias(rows));
let gets=0;Object.defineProperty(rows[63],'c',{configurable:true,get(){gets++;rows[0].a=10;return 3;}});
console.log('late getter',repeated(rows),gets);gets=0;console.log('second call',alias(rows),gets);
Object.defineProperty(rows[63],'c',{configurable:true,writable:true,value:3});console.log('restored descriptor',repeated(rows));
rows=make();rows[63].c=undefined;console.log('undefined',Number.isNaN(repeated(rows)));rows[63].c=3;console.log('defined again',repeated(rows));
rows=make();delete rows[63].c;console.log('missing',Number.isNaN(repeated(rows)));
rows=make();let reads=0;const last=rows[63];Object.defineProperty(rows,'63',{get(){reads++;return last;}});console.log('array getter',repeated(rows),reads);
rows=make();const proxied=new Proxy(rows,{get(target,key,receiver){reads++;return Reflect.get(target,key,receiver);}});reads=0;console.log('proxy',repeated(proxied),reads);
rows=make();for(const row of rows){row.a=1e20;row.b=-1e20;row.c=1;}console.log('addition order',repeated(rows));
rows=make();for(const row of rows)Object.freeze(row);Object.freeze(rows);console.log('frozen',repeated(rows),alias(rows));
