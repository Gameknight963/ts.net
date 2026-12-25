function formatNumber(value: number): string {
  return String(value);
}

function formatBoolean(value: boolean): string {
  return String(value);
}

function formatString(value: string): string {
  return String(value);
}

console.log(
  String(),
  formatString("text"),
  formatNumber(12.5),
  formatBoolean(true),
  String(null),
);
