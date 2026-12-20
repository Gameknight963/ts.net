function staleGuard(): boolean {
  let current: string | null = "before";
  if (current != null) {
    current = null;
    console.log(current);
    return current === null;
  }
  return false;
}

console.log(staleGuard());
