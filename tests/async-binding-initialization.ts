export {};
async function before():Promise<void>{
    try {
        // @ts-expect-error Deliberate read before lexical initialization.
        console.log(value);
    }catch(error){console.log('before',error instanceof ReferenceError);}
    await 0;let value=1;
}
async function neverRead():Promise<void>{await 0;let unused=2;}
async function repeated():Promise<number>{var value=0;await 0;var value=3;const read=()=>value;await 0;return read();}
async function assigned():Promise<number>{let value=0;await 0;value=4;await 0;return value;}
async function scope(value:number):Promise<()=>number>{let read=()=>0;{let inner=value;read=()=>++inner;await 0;inner++;}return read;}
before();neverRead().then(()=>console.log('unused done'));
repeated().then(value=>console.log('repeated',value));assigned().then(value=>console.log('assigned',value));
Promise.all([scope(10),scope(20)]).then(reads=>console.log(reads[0](),reads[1](),reads[0]()));
