export {};
let log='';
outer: for(let i=0;i<3;i++) {
    for(let j=0;j<3;j++){log+=i+':'+j+';';if(j==1)continue outer;}
}
console.log('outer continue',log);
log='';exit:{log+='a';if(log==='a')break exit;log+='wrong';}console.log('block',log);
log='';first:second:for(let i=0;i<3;i++){log+=i;if(i==1)break first;}console.log('labels',log);
const reads:(()=>number)[]=[];
outerCapture:for(let i=0;i<3;i++){reads.push(()=>i);for(let j=0;j<1;j++){continue outerCapture;}}
console.log('cells',reads.map(read=>read()).join(','));
log='';for(let i=0;i<4;i++){try{log+='t'+i;}finally{if(i==1)continue;if(i==2)break;log+='f';}}console.log('finally jumps',log);
log='';exitFinally:{try{throw 'pending';}finally{log+='f';break exitFinally;}}console.log('override throw',log);
log='';outerFinally:for(let i=0;i<3;i++){try{for(let j=0;j<2;j++){try{log+='b';}finally{continue outerFinally;}}}finally{log+='o';}}console.log('nested finally',log);
log='';for(let i=0;i<3;i++){try{try{throw 'pending';}finally{continue;}}catch{log+='wrong';}finally{log+='f';}}console.log('skip catch',log);
log='';for(let i=0;i<3;i++){try{}finally{for(let j=0;j<2;j++){if(j==0)continue;log+=i;}if(i==1)break;}}console.log('local jumps',log);
log='';let d=0;do{d++;try{}finally{if(d<3)continue;break;}}while((log+='c',true));console.log('do',d,log);
let closes=0;
function source(fail:boolean=false):any{let index=0;const iterator:any={};iterator[Symbol.iterator]=()=>iterator;iterator.next=()=>({done:index>=3,value:index++});iterator.return=()=>{closes++;if(fail)throw 'close';return {done:true};};return iterator;}
log='';closes=0;for(const value of source()){try{}finally{if(value<2)continue;break;}}console.log('iterator same',closes);
log='';closes=0;outerIterator:for(let i=0;i<2;i++){for(const value of source()){try{}finally{log+=i;continue outerIterator;}}}console.log('iterator outer',log,closes);
closes=0;try{for(const value of source(true)){try{}finally{break;}}}catch(error){console.log('close break',error,closes);}
closes=0;try{outerError:for(let i=0;i<2;i++){for(const value of source(true)){try{}finally{continue outerError;}}}}catch(error){console.log('close continue',error,closes);}
let value=0;switch(value){case 0:try{}finally{value=1;break;}default:value=2;}console.log('switch finally',value);
function overriding():number{exit:{try{try{return 1;}finally{break exit;}}finally{log+='x';}}return 2;}
log='';console.log('return override',overriding(),log);
log='';closes=0;for(const item of source()){switch(item){case 0:try{}finally{break;}default:log+='s';}localExit:{try{log+='l';}finally{break localExit;}}}console.log('internal breaks',log,closes);
log='';outerOverride:for(let i=0;i<3;i++){try{try{}finally{continue outerOverride;}}finally{log+='b';break outerOverride;}}console.log('jump override',log);
function jumpReturn():number{exit:for(let i=0;i<2;i++){try{}finally{try{break exit;}finally{return 8;}}}return 9;}
console.log('jump return',jumpReturn());
log='';try{exitThrow:{try{}finally{try{break exitThrow;}finally{throw 'override';}}}}catch(error){console.log('jump throw',error);}

function storeBoxedIndices() {
    const result: any = {};
    for (let i = 0; i < 3; i++) {
        for (let start = 0, end = 1; start < end; start++) result[i] = i;
    }
    return result;
}
console.log('nested boxed index', storeBoxedIndices()[2]);
