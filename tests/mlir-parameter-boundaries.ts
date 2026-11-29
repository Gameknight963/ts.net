export {};
function fixed(value:number=1):number{return value;}
function badSpread():number {
    const tuple:[any]=["bad"];
    return fixed(...tuple);
}
function numberMissing():number {
    const tuple:[number?]=[];
    tuple.length=1;
    return fixed(...tuple);
}
