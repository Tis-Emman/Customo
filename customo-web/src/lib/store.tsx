"use client";
import { createContext, useContext, useEffect, useReducer, ReactNode, Dispatch } from "react";
import type { Dish, Ingredient, Opt } from "./menu";
import type { Order, OrderType } from "./api";

export type Line = { key: string; dish: Dish; qty: number; opts: Opt[]; removed: Ingredient[] };
// ready = the saved session has been loaded from this browser (not saved itself)
// note: allergies not on the list, or other dietary needs, typed by the customer
// placed: this party's orders (id + key) so the confirmation screen can follow them in the kitchen
export type Placed = { id: number; key: string };
type S = {
  mode: OrderType | null; table: number; tableToken: string | null; allergies: string[]; note: string; cart: Line[];
  last: Order | null; placed: Placed[]; ready: boolean;
};
type A =
  | { t: "mode"; m: OrderType | null } | { t: "table"; n: number; token: string } | { t: "clearTable" }
  | { t: "allergies"; a: string[] } | { t: "note"; v: string } | { t: "add"; l: Line } | { t: "remove"; key: string }
  | { t: "done"; order: Order } | { t: "reset" } | { t: "hydrate"; s: Partial<S> | null };

const empty: S = { mode: null, table: 0, tableToken: null, allergies: [], note: "", cart: [], last: null, placed: [], ready: false };

function reduce(s: S, a: A): S {
  switch (a.t) {
    case "mode": return { ...s, mode: a.m };
    case "table": return { ...s, table: a.n, tableToken: a.token };
    case "clearTable": return { ...s, table: 0, tableToken: null };
    case "allergies": return { ...s, allergies: a.a };
    case "note": return { ...s, note: a.v.slice(0, 200) };
    case "add": return { ...s, cart: [...s.cart, a.l] };
    case "remove": return { ...s, cart: s.cart.filter((l) => l.key !== a.key) };
    case "done": return {
      ...s, cart: [], last: a.order,
      placed: a.order.key ? [...s.placed.filter((p) => p.id !== a.order.id), { id: a.order.id, key: a.order.key }].slice(-10) : s.placed,
    };
    // New customer on this device: forget everything about the last one
    case "reset": return { ...empty, ready: true };
    case "hydrate": return { ...empty, ...a.s, ready: true };
    default: return s;
  }
}

export const unit = (l: Line) => l.dish.price + l.opts.reduce((t, o) => t + o.delta, 0);
export const total = (c: Line[]) => c.reduce((t, l) => t + unit(l) * l.qty, 0);
// Allergens the customer declared that are still on the plate: the dish minus what was left out, plus what the options add
export const conflicts = (d: Dish, allergies: string[], removed: Ingredient[] = [], opts: Opt[] = []) => {
  const gone = new Set(removed.map((r) => r.id));
  const onPlate = [...d.ingredients.filter((i) => !gone.has(i.id)).flatMap((i) => i.allergens), ...opts.flatMap((o) => o.allergens)];
  return [...new Set(onPlate.filter((a) => allergies.includes(a)))];
};
export const matches = (allergens: string[], allergies: string[]) => allergens.filter((a) => allergies.includes(a));
// The ingredients to remove to make the dish safe, or null if any of them is required
export function fix(d: Dish, allergies: string[]): Ingredient[] | null {
  const bad = d.ingredients.filter((i) => matches(i.allergens, allergies).length);
  return bad.length > 0 && bad.every((i) => i.removable) ? bad : null;
}
export const peso = (n: number) => `₱${Number.isInteger(n) ? n : n.toFixed(2)}`;
// Why a cart line can't be sent any more (its dish or an ingredient sold out after it was added), or null
export function lineIssue(l: Line, dishes: Dish[] | null, t: Tr = plain): string | null {
  if (!dishes) return null;                    // menu not loaded yet: the API checks again on confirm
  const now = dishes.find((x) => x.id === l.dish.id);
  if (!now || !now.available) return t("Sold out. Please remove it.");   // gone = taken off the menu
  const gone = new Set(l.removed.map((r) => r.id));
  const out = [
    ...now.ingredients.filter((i) => !i.available && !gone.has(i.id)),
    ...now.options.filter((o) => !o.available && l.opts.some((p) => p.id === o.id)),
  ];
  return out.length ? t("{list} sold out. Please remove and add it again.", { list: out.map((i) => i.name).join(", ") }) : null;
}
// "Table 4" or "Take-out" (pass the t() from useT() to translate it)
type Tr = (s: string, vars?: Record<string, string | number>) => string;
const plain: Tr = (s, vars) => (vars ? s.replace(/\{(\w+)\}/g, (_, k) => String(vars[k])) : s);
export const where = (s: { mode: OrderType | null; table: number }, t: Tr = plain) =>
  s.mode === "TakeOut" ? t("Take-out") : s.table ? t("Table {n}", { n: s.table }) : t("No table");
// The customer can order once they chose take-out, or dine-in with a table
export const canOrder = (s: S) => s.mode === "TakeOut" || (s.mode === "DineIn" && s.tableToken !== null);

// The session is saved in this browser, so a refresh keeps the table, allergies, and cart
const SAVE = "customo-session";
const Ctx = createContext<{ s: S; d: Dispatch<A>; ready: boolean }>(null!);
export function Provider({ children }: { children: ReactNode }) {
  const [s, d] = useReducer(reduce, empty);
  const ready = s.ready;

  useEffect(() => {
    let saved: Partial<S> | null = null;
    try {
      const raw = localStorage.getItem(SAVE);
      if (raw) saved = JSON.parse(raw);
    } catch { /* storage blocked or bad data: start fresh */ }
    d({ t: "hydrate", s: saved });
  }, []);
  useEffect(() => {
    if (!ready) return;
    try { localStorage.setItem(SAVE, JSON.stringify({ ...s, ready: undefined })); } catch { /* storage blocked */ }
  }, [s, ready]);

  return <Ctx.Provider value={{ s, d, ready }}>{children}</Ctx.Provider>;
}
export const useStore = () => useContext(Ctx);
