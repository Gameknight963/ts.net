export {};
export function fixed(value:number=1):number{return value;}
export function badSpread():number {
    const tuple:[any]=["bad"];
    return fixed(...tuple);
}
export function numberMissing():number {
    const tuple:[number?]=[];
    tuple.length=1;
    return fixed(...tuple);
}
