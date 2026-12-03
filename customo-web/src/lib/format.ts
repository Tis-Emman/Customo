// ₱1,234.50
export const money = (n: number) =>
  `₱${n.toLocaleString("en-PH", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

export const RESTAURANT = process.env.NEXT_PUBLIC_RESTAURANT_NAME ?? "Customo";

export const timeOf = (ms: number) => new Date(ms).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
export const dateTimeOf = (ms: number) =>
  new Date(ms).toLocaleString([], { year: "numeric", month: "short", day: "numeric", hour: "2-digit", minute: "2-digit" });
