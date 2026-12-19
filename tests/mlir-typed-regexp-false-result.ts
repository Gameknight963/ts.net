function pretendRegex(): RegExp {
    return 'plain' as unknown as RegExp;
}

const holder = { regex: pretendRegex() };
console.log(typeof holder.regex, holder.regex === ('plain' as unknown as RegExp));
