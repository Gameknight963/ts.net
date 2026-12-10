const bmp=1,astral=2;
export {bmp as '\uE000',astral as '\u{1F600}'};
export let changing=1;
export function update():void {changing++;}

export function readChanging(this: { changing: number }, value: number = this.changing): number {
    return value;
}
