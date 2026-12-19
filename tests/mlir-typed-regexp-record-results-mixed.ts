function chooseRegex(value: boolean): RegExp | string {
    return value ? new RegExp('x') : 'plain';
}

const holder = { result: chooseRegex(false) };
console.log(typeof holder.result, holder.result === 'plain');
