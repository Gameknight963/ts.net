export {};
async function main(): Promise<void> {
 const one=Promise.resolve(1),two=Promise.resolve(2);
 console.log('settled',(await Promise.all([one,two,one])).join(','));
 type Deferred = {promise:Promise<number>;resolve:(value:number)=>void};
 const first=(Promise as any).withResolvers() as Deferred,second=(Promise as any).withResolvers() as Deferred;
 const pending=Promise.all([first.promise,second.promise]);
 second.resolve(20);first.resolve(10);
 console.log('pending',(await pending).join(','));
 const duplicate=(Promise as any).withResolvers() as Deferred;
 const duplicateAll=Promise.all([duplicate.promise,one,duplicate.promise]);
 const duplicateSettled=Promise.allSettled([duplicate.promise,Promise.reject('bad'),duplicate.promise]);
 const duplicateRace=Promise.race([duplicate.promise,duplicate.promise]);
 const duplicateAny=Promise.any([Promise.reject('first'),duplicate.promise,duplicate.promise]);
 duplicate.resolve(4);
 console.log('duplicate all',(await duplicateAll).join(','));
 console.log('duplicate settled',(await duplicateSettled).map(v=>v.status==='fulfilled'?v.value:v.reason).join(','));
 console.log('duplicate race',await duplicateRace,'any',await duplicateAny);
 const rejected=Promise.reject('duplicate');
 try {await Promise.any([rejected,Promise.reject('middle'),rejected]);}
 catch(error) {const errors=(error as AggregateError).errors;console.log('duplicate errors',errors.length,errors.join(','));}
 const ownValues=await Promise.all([Promise.resolve(null),Promise.resolve(undefined),Promise.resolve(0)]);
 console.log('native own keys',ownValues.length,Object.keys(ownValues).join(','));
 for(let i=0;i<ownValues.length;i++) {
  const descriptor=Object.getOwnPropertyDescriptor(ownValues,String(i))!;
  console.log('native own value',i,descriptor.value,descriptor.writable,descriptor.enumerable,descriptor.configurable);
 }
 const exposedLengths:number[]=[];
 Object.defineProperty(Array.prototype,'then',{configurable:true,get(){
  exposedLengths.push(this.length);this.length=20000;this[19999]='grown';this.length=0;return undefined;
 }});
 const exposed=await Promise.all([one,two,one]);
 delete (Array.prototype as any).then;
 console.log('result publication',exposedLengths.join(','),exposed.length);
 console.log('settled states',(await Promise.allSettled([one,Promise.reject('bad'),two])).map(v=>v.status).join(','));
 console.log('race',await Promise.race([one,two]),'any',await Promise.any([Promise.reject('bad'),two]));

 const indexed=[one,two];let indexReads=0;
 Object.defineProperty(indexed,'0',{configurable:true,get(){indexReads++;indexed[1]=Promise.resolve(9);return one;}});
 console.log('indexed getter',(await Promise.all(indexed)).join(','),indexReads);
 const described=[one,two];
 Object.defineProperty(described,'1',{value:Promise.resolve(12),writable:false,enumerable:false,configurable:false});
 console.log('indexed data descriptor',(await Promise.all(described)).join(','));
 const overridden=Promise.resolve(5) as any;
 Object.defineProperty(overridden,'then',{configurable:true,get(){return (fulfill:(value:number)=>void)=>fulfill(8);}});
 console.log('own then',(await Promise.all([one,overridden])).join(','));
 const prototype=Promise.prototype;
 const thenDescriptor=Object.getOwnPropertyDescriptor(prototype,'then')!;
 let thenReads=0;
 Object.defineProperty(prototype,'then',{configurable:true,get(){thenReads++;return thenDescriptor.value;}});
 const intercepted=Promise.all([one,two]);
 Object.defineProperty(prototype,'then',thenDescriptor);
 console.log('then getter',thenReads,(await intercepted).join(','));
 const speciesDescriptor=Object.getOwnPropertyDescriptor(Promise,Symbol.species)!;
 let speciesReads=0;
 Object.defineProperty(Promise,Symbol.species,{configurable:true,get(){speciesReads++;return Promise;}});
 const species=Promise.all([one,two]);
 Object.defineProperty(Promise,Symbol.species,speciesDescriptor);
 console.log('species getter',speciesReads,(await species).join(','));
 const constructorDescriptor=Object.getOwnPropertyDescriptor(prototype,'constructor')!;
 let constructorReads=0;
 Object.defineProperty(prototype,'constructor',{configurable:true,get(){constructorReads++;return Promise;}});
 const constructors=Promise.all([one,two]);
 Object.defineProperty(prototype,'constructor',constructorDescriptor);
 console.log('constructor getter',constructorReads,(await constructors).join(','));

 const own=Promise.resolve(3);
 Object.defineProperty(own,'then',{get(){return (fulfill:(value:number)=>void)=>fulfill(30);}});
 console.log('own then',(await Promise.all([one,own,two])).join(','));
 const input=[one,two];let indexedReads=0;
 Object.defineProperty(input,'0',{get(){indexedReads++;input[1]=Promise.resolve(40);return one;},configurable:true});
 console.log('indexed getter',(await Promise.all(input)).join(','),indexedReads);
 const defined=[one,two];
 Object.defineProperty(defined,'0',{value:Promise.resolve(50),writable:false,configurable:true});
 console.log('indexed data',(await Promise.all(defined)).join(','));
 const custom=[one,two];
 custom[Symbol.iterator]=function*(){yield Promise.resolve(60);yield one;return undefined;};
 console.log('custom iterator',(await Promise.all(custom)).join(','));
 const holes=await Promise.all([,one]);
 console.log('holes',holes.join(','),Object.hasOwn(holes,0));
 const order:string[]=[];
 queueMicrotask(()=>order.push('before'));
 const batch=Promise.all([one,two]).then(values=>{order.push(values.join(','));});
 queueMicrotask(()=>order.push('after'));
 await batch;console.log('order',order.join('|'));
}
main().catch(error=>console.log('unexpected',String(error)));
