export {};
const input:number[]=[];for(let i=0;i<10000;i++)input.push(i);
function work():number {input[0]=0;let checksum=0;for(let pass=0;pass<1000;pass++){input[0]=input[0]+1;input.copyWithin(5000,0,5000);checksum+=input[5000];}return checksum;}
console.log(work());
