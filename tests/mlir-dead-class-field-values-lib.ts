class TokenFactory {
    value(): number { return 42; }
}

class Owner {
    factory = TokenFactory;
    value(): number { return 1; }
}

export const owner = new Owner();
