function makeRegex(): RegExp {
    return new RegExp('^x');
}

function forwardRegex(): RegExp {
    return makeRegex();
}

const regex = forwardRegex();
const holder = { regex };
console.log(holder.regex.test('xxx'), holder.regex.test('yyy'));
