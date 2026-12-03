import type { Dish, Ingredient, Opt } from "./menu";
import { lockStaff, staffToken } from "./staff";

export const API = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5080";

export type OrderType = "DineIn" | "TakeOut";
export type OrderStatus = "New" | "Preparing" | "Ready" | "Served" | "Cancelled";
export type OrderItem = { name: string; qty: number; opts: string[]; removed: string[]; conflict: boolean; unitPrice: number };
// needsAck: has allergies or an allergy note, so a cook must acknowledge it before it moves on.
// key: only on the device that placed the order; lets it follow and cancel the order.
export type Order = {
  id: number; type: OrderType; table: number | null; allergies: string[]; allergyNote: string | null;
  needsAck: boolean; acked: boolean; items: OrderItem[]; total: number; createdAt: number;
  status: OrderStatus; paid: boolean; cancelReason: string | null; key?: string | null;
};
export type NewOrder = {
  type: OrderType; table: number | null; tableToken: string | null; allergies: string[]; allergyNote: string | null;
  items: { menuItemId: number; quantity: number; optionIds: number[]; removedIngredientIds: number[] }[];
};
export type Track = { id: number; type: OrderType; table: number | null; status: OrderStatus; cancelReason: string | null; paid: boolean; createdAt: number };

// The API answers errors with a plain message (sometimes JSON-quoted, sometimes a problem object); show it as text
export class ApiError extends Error {
  constructor(public status: number, message: string) { super(message); }
}
async function fail(r: Response): Promise<never> {
  // A staff call was refused: the token expired or the PIN changed, so lock this screen
  if (r.status === 401 && staffToken()) lockStaff();
  const text = await r.text();
  let msg = text;
  try {
    const j = JSON.parse(text);
    if (typeof j === "string") msg = j;
    else if (j && typeof j.detail === "string") msg = j.detail;
    else if (j && typeof j.title === "string") msg = j.title;
  } catch { /* plain text */ }
  if (r.status === 401) msg = "Please sign in again.";
  if (r.status === 429) msg = "Too many tries. Wait a minute and try again.";
  throw new ApiError(r.status, msg || `Request failed (${r.status})`);
}

function headers(json: boolean): HeadersInit {
  const h: Record<string, string> = {};
  if (json) h["Content-Type"] = "application/json";
  const t = staffToken();
  if (t) h.Authorization = `Bearer ${t}`;
  return h;
}

async function get<T>(path: string): Promise<T> {
  const r = await fetch(`${API}${path}`, { cache: "no-store", headers: headers(false) });
  if (!r.ok) await fail(r);
  return r.json();
}
async function send(path: string, method: string, body?: unknown): Promise<Response> {
  const r = await fetch(`${API}${path}`, {
    method, headers: headers(body !== undefined),
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!r.ok) await fail(r);
  return r;
}
const json = async <T>(r: Promise<Response>): Promise<T> => (await r).json();

// ---------- Staff ----------
// The API checks the PIN. An older API has no staff login at all; then the PIN is checked here
// (NEXT_PUBLIC_STAFF_PIN, default 1234) until the API is updated.
const FALLBACK_PIN = process.env.NEXT_PUBLIC_STAFF_PIN || "1234";
export const staffLogin = async (pin: string): Promise<{ token: string; expiresAt: number }> => {
  try { return await json<{ token: string; expiresAt: number }>(send("/api/staff/login", "POST", { pin })); }
  catch (e) {
    if (!(e instanceof ApiError && (e.status === 404 || e.status === 405))) throw e;
    if (pin !== FALLBACK_PIN) throw new ApiError(401, "Wrong PIN");
    return { token: "local", expiresAt: Date.now() + 12 * 3600 * 1000 };
  }
};

// ---------- Menu ----------
// Fills in fields an older API version leaves out (one "allergen" per ingredient, options without allergens),
// so the menu keeps working while the website and the API are updated at different times
type RawIngredient = Partial<Ingredient> & { allergen?: string | null };
type RawDish = Omit<Partial<Dish>, "ingredients" | "options"> & { ingredients?: RawIngredient[]; options?: Partial<Opt>[] };
export const fetchMenu = async () => (await get<RawDish[]>("/api/menu")).map((d): Dish => ({
  id: d.id!, name: d.name ?? "", cat: d.cat ?? "", price: d.price ?? 0, description: d.description ?? null,
  allergens: d.allergens ?? [], available: d.available ?? true,
  ingredients: (d.ingredients ?? []).map((i) => ({
    id: i.id!, name: i.name ?? "", removable: i.removable ?? false, available: i.available ?? true,
    allergens: i.allergens ?? (i.allergen ? [i.allergen] : []),
  })),
  options: (d.options ?? []).map((o) => ({
    id: o.id!, type: o.type ?? "Extra", name: o.name ?? "", delta: o.delta ?? 0,
    allergens: o.allergens ?? [], available: o.available ?? true,
  })),
}));
export const fetchAllergens = () => get<string[]>("/api/allergens");
export const fetchCategories = () => get<string[]>("/api/categories");

// ---------- Orders ----------
// An older API only knows "open" and "done" orders, with no acknowledge step. Then this screen keeps
// Cooking/Ready and acknowledged in memory, and "Served" calls the old /complete.
const oldStatus = new Map<number, OrderStatus>();
const oldAcked = new Set<number>();
const isMissing = (e: unknown) => e instanceof ApiError && (e.status === 404 || e.status === 405);
export const normalizeOrder = (o: Partial<Order> & { id: number }): Order => ({
  ...o,
  id: o.id, type: o.type ?? "DineIn", table: o.table ?? null, total: o.total ?? 0, createdAt: o.createdAt ?? Date.now(),
  allergies: o.allergies ?? [], allergyNote: o.allergyNote ?? null,
  // Older API: any order with allergies still gets the banner and must be acknowledged on this screen
  needsAck: o.needsAck ?? (o.allergies?.length ?? 0) > 0, acked: o.acked ?? oldAcked.has(o.id),
  status: o.status ?? oldStatus.get(o.id) ?? "New", paid: o.paid ?? false, cancelReason: o.cancelReason ?? null,
  items: (o.items ?? []).map((i) => ({ ...i, opts: i.opts ?? [], removed: i.removed ?? [], unitPrice: i.unitPrice ?? 0 })),
});
export const fetchOrders = async () => (await get<Order[]>("/api/orders")).map(normalizeOrder);
export const postOrder = (body: NewOrder) => json<Order>(send("/api/orders", "POST", body));
export const setOrderStatus = async (id: number, status: "Preparing" | "Ready" | "Served") => {
  try { await send(`/api/orders/${id}/status`, "POST", { status }); }
  catch (e) {
    if (!isMissing(e)) throw e;
    if (status === "Served") { await send(`/api/orders/${id}/complete`, "POST"); oldStatus.delete(id); }
    else oldStatus.set(id, status);
  }
};
export const ackOrder = async (id: number) => {
  try { await send(`/api/orders/${id}/ack`, "POST"); }
  catch (e) { if (!isMissing(e)) throw e; oldAcked.add(id); }
};
export const cancelOrder = async (id: number, opts: { key?: string | null; reason?: string }) => {
  try { await send(`/api/orders/${id}/cancel`, "POST", { key: opts.key ?? null, reason: opts.reason ?? null }); }
  catch (e) {
    if (isMissing(e)) throw new ApiError(404, "Cancelling needs the server update. For now, mark the order served.");
    throw e;
  }
};
export const trackOrder = (id: number, key: string) => get<Track>(`/api/orders/${id}/track?key=${encodeURIComponent(key)}`);
export const fetchBoard = () => get<{ preparing: number[]; ready: number[] }>("/api/board");

// ---------- Tables ----------
export type TableCall = "Waiter" | "Bill";
export type Table = { number: number; taken: boolean; mine: boolean; ordered: boolean; call: TableCall | null; callAt: number | null };

export const fetchTables = (token: string | null) =>
  get<Table[]>(`/api/tables${token ? `?token=${encodeURIComponent(token)}` : ""}`);

// Returns the claim token, or null if the table is taken
export async function claimTable(number: number, token: string | null): Promise<string | null> {
  const r = await fetch(`${API}/api/tables/${number}/claim`, {
    method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ token }),
  });
  if (r.status === 409) return null;
  if (!r.ok) throw new Error("claim failed");
  return (await r.json()).token;
}

// Customer gives back a table they picked by mistake (the API refuses once they have ordered)
export const leaveTable = (number: number, token: string) => send(`/api/tables/${number}/leave`, "POST", { token }).catch(() => {});
export const callStaff = async (number: number, token: string, kind: TableCall) => { await send(`/api/tables/${number}/call`, "POST", { token, kind }); };
export const clearCall = async (number: number) => { await send(`/api/tables/${number}/call/clear`, "POST"); };
// Staff free a table. Without force, the API answers 409 { unpaid } when the table still owes money.
export async function releaseTable(number: number, force = false): Promise<{ ok: true } | { ok: false; unpaid: number }> {
  const r = await fetch(`${API}/api/tables/${number}/release${force ? "?force=true" : ""}`, { method: "POST", headers: headers(false) });
  if (r.status === 409) return { ok: false, unpaid: (await r.json()).unpaid ?? 0 };
  if (!r.ok) await fail(r);
  return { ok: true };
}

// ---------- Inventory ----------
export type StockItem = {
  id: number; name: string; unit: string; stock: number | null; lowAt: number | null;
  available: boolean; allergens: string[]; usedIn: string[];
};
export type Movement = { id: number; ingredient: string; unit: string; change: number; reason: string; orderId: number | null; note: string | null; at: number };
export type StockKind = "restock" | "waste" | "count" | "untrack";

// An older API sends one "allergen" per ingredient
export const fetchInventory = async () =>
  (await get<(StockItem & { allergen?: string | null })[]>("/api/inventory")).map((i) => ({
    ...i, allergens: i.allergens ?? (i.allergen ? [i.allergen] : []), usedIn: i.usedIn ?? [],
  }));
export const fetchMovements = () => get<Movement[]>("/api/inventory/movements?take=40");
export const saveStockSettings = (id: number, s: { unit: string; lowAt: number | null; isAvailable: boolean }) =>
  send(`/api/inventory/${id}`, "PUT", s);
export const changeStock = (id: number, kind: StockKind, amount: number, note?: string) =>
  send(`/api/inventory/${id}/stock`, "POST", { kind, amount, note: note || null });

// Ingredient status used by the inventory panel and the kitchen badge
export type StockStatus = "off" | "out" | "low" | "ok" | "untracked";
export function stockStatus(i: StockItem): StockStatus {
  if (!i.available) return "off";
  if (i.stock === null) return "untracked";
  if (i.stock <= 0) return "out";
  if (i.lowAt !== null && i.stock <= i.lowAt) return "low";
  return "ok";
}

// ---------- Billing ----------
export type DiscountType = "None" | "Senior" | "Pwd";
export type PayMethod = "Cash" | "Card" | "GCash";
export type OpenBill = { id: string; label: string; table: number | null; orders: Order[]; subtotal: number; call: TableCall | null; allServed: boolean };
export type Bill = {
  subtotal: number; discountType: DiscountType; discountPersons: number; guests: number; discountableShare: number;
  vatExempt: number; discount: number; vatableSales: number; vat: number; total: number;
};
export type Receipt = {
  id: number; at: number; table: number | null; orderIds: number[];
  lines: { name: string; qty: number; unitPrice: number; amount: number; notes: string[] }[];
  bill: Bill; method: PayMethod; tendered: number; change: number; reference: string | null;
};
export type PaymentRow = { id: number; at: number; table: number | null; total: number; method: PayMethod; discount: DiscountType; orders: number[] };
type BillInput = { orderIds: number[]; discountType: DiscountType; discountPersons: number; guests: number };

export const fetchOpenBills = () => get<OpenBill[]>("/api/billing/open");
export const quoteBill = (b: BillInput) => json<Bill>(send("/api/billing/quote", "POST", b));
export const payBill = (b: BillInput & { method: PayMethod; tendered: number; reference: string | null }) =>
  json<Receipt>(send("/api/billing/pay", "POST", b));
export const fetchReceipt = (id: number) => get<Receipt>(`/api/billing/receipts/${id}`);
export const fetchPayments = () => get<PaymentRow[]>("/api/billing/payments");

// ---------- Admin ----------
export type NamedId = { id: number; name: string };
export type AdminIngredient = { id: number; name: string; unit: string; allergenIds: number[] };
export type AdminOption = { id: number | null; type: "Size" | "Extra" | "Swap"; name: string; delta: number; ingredients: { ingredientId: number; quantity: number }[] };
export type AdminDish = {
  id: number; name: string; categoryId: number; price: number; description: string | null; isActive: boolean;
  ingredients: { ingredientId: number; removable: boolean; quantity: number }[]; options: AdminOption[];
};
export type AdminMenu = { categories: NamedId[]; allergens: NamedId[]; ingredients: AdminIngredient[]; dishes: AdminDish[] };
export type DishInput = Omit<AdminDish, "id">;

export const fetchAdminMenu = () => get<AdminMenu>("/api/admin/menu");
export const createDish = (d: DishInput) => json<AdminDish>(send("/api/admin/dishes", "POST", d));
export const updateDish = (id: number, d: DishInput) => json<AdminDish>(send(`/api/admin/dishes/${id}`, "PUT", d));
export const createIngredient = (i: { name: string; unit: string; allergenIds: number[] }) =>
  json<AdminIngredient>(send("/api/admin/ingredients", "POST", i));
export const updateIngredient = (id: number, i: { name: string; unit: string; allergenIds: number[] }) =>
  json<AdminIngredient>(send(`/api/admin/ingredients/${id}`, "PUT", i));

// ---------- Reports ----------
export type Report = {
  from: string; to: string; orders: number; takeOut: number; cancelled: number; allergyOrders: number;
  ordered: number; averageOrder: number; unpaid: number; sales: number; bills: number; discounts: number; discountedBills: number;
  byMethod: { method: PayMethod; total: number; count: number }[];
  byDay: { date: string; orders: number; sales: number }[];
  topDishes: { name: string; qty: number; revenue: number }[];
  waste: { ingredient: string; unit: string; amount: number }[];
};
export const fetchReport = (days: number) => get<Report>(`/api/reports?days=${days}`);
