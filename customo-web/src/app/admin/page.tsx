"use client";
import { useEffect, useMemo, useState } from "react";
import { EyeOff, Plus, Printer, Trash2, X } from "lucide-react";
import QRCode from "qrcode";
import StaffGate, { StaffNav } from "@/components/StaffGate";
import {
  AdminDish, AdminIngredient, AdminMenu, AdminOption, ApiError, createDish, createIngredient, DishInput, fetchAdminMenu, fetchTables,
  Table, updateDish, updateIngredient,
} from "@/lib/api";
import { useLive } from "@/lib/live";
import { money } from "@/lib/format";

export default function AdminPage() {
  return <StaffGate><Admin /></StaffGate>;
}

const input = "h-12 rounded-xl border border-[#4A423A] bg-[#1E1A16] px-3 text-lg text-[#F5EDE0] placeholder:text-[#8F806C]";
const btn = "h-12 cursor-pointer rounded-xl px-4 font-bold disabled:cursor-not-allowed disabled:opacity-40";
const TABS = [{ id: "dishes", label: "Dishes" }, { id: "ingredients", label: "Ingredients" }, { id: "qr", label: "Table QR codes" }] as const;

function Admin() {
  const { data: menu, failed, reload } = useLive<AdminMenu>(fetchAdminMenu, "MenuChanged", 60000);
  const [tab, setTab] = useState<(typeof TABS)[number]["id"]>("dishes");

  return (
    <main className="min-h-screen bg-[#1E1A16] p-6 text-[#F5EDE0] print:bg-white print:p-0 sm:p-8">
      <div className="print:hidden">
        <StaffNav />
        <h1 className="mb-4 font-display text-4xl font-bold">Menu</h1>
        <div className="mb-6 flex flex-wrap gap-2" role="tablist">
          {TABS.map((t) => (
            <button key={t.id} role="tab" aria-selected={tab === t.id} onClick={() => setTab(t.id)}
              className={`h-11 cursor-pointer rounded-full px-4 font-bold ${tab === t.id ? "bg-[#F5EDE0] text-[#1E1A16]" : "bg-[#3A342D]"}`}>{t.label}</button>
          ))}
        </div>
        {failed && !menu && <p role="alert" className="rounded-xl bg-[#7A2E1B] p-3 font-bold">Can&apos;t reach the server. <button className="underline" onClick={reload}>Try again</button></p>}
        {!menu && !failed && <p className="text-[#C9BBA6]">Loading…</p>}
      </div>
      {menu && tab === "dishes" && <Dishes menu={menu} onSaved={reload} />}
      {menu && tab === "ingredients" && <Ingredients menu={menu} onSaved={reload} />}
      {tab === "qr" && <TableCodes />}
    </main>
  );
}

// ---------- Dishes ----------
function Dishes({ menu, onSaved }: { menu: AdminMenu; onSaved: () => void }) {
  const [editing, setEditing] = useState<AdminDish | "new" | null>(null);
  const ingName = (id: number) => menu.ingredients.find((i) => i.id === id)?.name ?? "?";
  return (
    <section>
      <button onClick={() => setEditing("new")} className={`${btn} mb-5 flex items-center gap-2 bg-[#2F5D3A] text-white`}>
        <Plus aria-hidden="true" className="h-5 w-5" /> Add a dish
      </button>
      {menu.categories.map((c) => {
        const list = menu.dishes.filter((d) => d.categoryId === c.id);
        if (!list.length) return null;
        return (
          <div key={c.id} className="mb-6">
            <h2 className="mb-2 font-display text-2xl font-bold">{c.name}</h2>
            <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
              {list.map((d) => (
                <button key={d.id} onClick={() => setEditing(d)}
                  className={`flex cursor-pointer flex-col gap-1 rounded-2xl bg-[#2B2621] p-4 text-left hover:bg-[#342E28] ${d.isActive ? "" : "opacity-60"}`}>
                  <span className="flex items-start justify-between gap-2">
                    <span className="font-display text-xl font-bold">{d.name}</span>
                    <span className="font-bold">{money(d.price)}</span>
                  </span>
                  {!d.isActive && <span className="flex items-center gap-1 text-sm font-bold text-[#FBBF24]"><EyeOff aria-hidden="true" className="h-4 w-4" /> Hidden from the menu</span>}
                  <span className="text-sm text-[#C9BBA6]">{d.ingredients.map((i) => ingName(i.ingredientId)).join(", ") || "No ingredients listed"}</span>
                  {d.options.length > 0 && <span className="text-sm text-[#8F806C]">Options: {d.options.map((o) => o.name).join(", ")}</span>}
                </button>
              ))}
            </div>
          </div>
        );
      })}
      {editing && <DishEditor menu={menu} dish={editing === "new" ? null : editing}
        onClose={() => setEditing(null)} onSaved={() => { setEditing(null); onSaved(); }} />}
    </section>
  );
}

function DishEditor({ menu, dish, onClose, onSaved }: { menu: AdminMenu; dish: AdminDish | null; onClose: () => void; onSaved: () => void }) {
  const [d, setD] = useState<DishInput>(() => dish
    ? { name: dish.name, categoryId: dish.categoryId, price: dish.price, description: dish.description, isActive: dish.isActive, ingredients: dish.ingredients, options: dish.options }
    : { name: "", categoryId: menu.categories[0]?.id ?? 1, price: 0, description: "", isActive: true, ingredients: [], options: [] });
  const [price, setPrice] = useState(String(d.price));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === "Escape") onClose(); };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [onClose]);

  const allergenName = (id: number) => menu.allergens.find((a) => a.id === id)?.name ?? "";
  const allergensOf = (ids: number[]) =>
    [...new Set(ids.flatMap((id) => menu.ingredients.find((i) => i.id === id)?.allergenIds ?? []))].sort((a, b) => a - b).map(allergenName);
  const dishAllergens = allergensOf(d.ingredients.map((i) => i.ingredientId));
  const unused = (taken: number[]) => menu.ingredients.filter((i) => !taken.includes(i.id));

  const setOpt = (k: number, o: Partial<AdminOption>) => setD({ ...d, options: d.options.map((x, i) => (i === k ? { ...x, ...o } : x)) });

  const save = async () => {
    const p = Number(price);
    if (!Number.isFinite(p) || p < 0) { setError("Enter a price of 0 or more."); return; }
    setBusy(true); setError("");
    const body = { ...d, price: p, description: d.description?.trim() || null };
    try {
      if (dish) await updateDish(dish.id, body); else await createDish(body);
      onSaved();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Can't reach the server. Try again.");
      setBusy(false);
    }
  };

  return (
    <div className="fixed inset-0 z-10 flex items-center justify-center bg-black/70 p-4" onClick={onClose}>
      <div role="dialog" aria-modal="true" aria-label={dish ? `Edit ${dish.name}` : "New dish"} onClick={(e) => e.stopPropagation()}
        className="flex max-h-full w-full max-w-3xl flex-col gap-5 overflow-y-auto rounded-2xl bg-[#2B2621] p-6">
        <div className="flex items-center justify-between">
          <h2 className="font-display text-3xl font-bold">{dish ? `Edit ${dish.name}` : "New dish"}</h2>
          <button aria-label="Close" onClick={onClose} className="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full bg-[#3A342D]"><X aria-hidden="true" className="h-5 w-5" /></button>
        </div>

        <div className="grid gap-3 sm:grid-cols-[1fr_180px_140px]">
          <label className="flex flex-col gap-1 text-sm text-[#C9BBA6]">Name
            <input value={d.name} maxLength={60} onChange={(e) => setD({ ...d, name: e.target.value })} className={input} />
          </label>
          <label className="flex flex-col gap-1 text-sm text-[#C9BBA6]">Category
            <select value={d.categoryId} onChange={(e) => setD({ ...d, categoryId: Number(e.target.value) })} className={input}>
              {menu.categories.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          </label>
          <label className="flex flex-col gap-1 text-sm text-[#C9BBA6]">Price (₱)
            <input type="number" inputMode="decimal" min={0} step="any" value={price} onChange={(e) => setPrice(e.target.value)} className={input} />
          </label>
        </div>
        <label className="flex flex-col gap-1 text-sm text-[#C9BBA6]">Description (shown to customers)
          <textarea value={d.description ?? ""} maxLength={300} rows={2} onChange={(e) => setD({ ...d, description: e.target.value })}
            className="resize-none rounded-xl border border-[#4A423A] bg-[#1E1A16] p-3 text-lg text-[#F5EDE0]" />
        </label>
        <label className="flex cursor-pointer items-center gap-3 font-bold">
          <input type="checkbox" checked={d.isActive} onChange={(e) => setD({ ...d, isActive: e.target.checked })} className="h-5 w-5" />
          Show on the menu
        </label>

        <fieldset className="flex flex-col gap-2">
          <legend className="mb-1 font-bold">Ingredients</legend>
          <p className="text-sm text-[#8F806C]">
            Allergens come from the ingredients. Required ingredients can&apos;t be left out by the customer.
            {dishAllergens.length > 0 && <> Contains: <b className="text-[#FBBF24]">{dishAllergens.join(", ")}</b>.</>}
          </p>
          {d.ingredients.map((l, k) => (
            <div key={k} className="flex flex-wrap items-center gap-2">
              <select value={l.ingredientId} aria-label="Ingredient" className={`${input} flex-1`}
                onChange={(e) => setD({ ...d, ingredients: d.ingredients.map((x, i) => (i === k ? { ...x, ingredientId: Number(e.target.value) } : x)) })}>
                {[menu.ingredients.find((i) => i.id === l.ingredientId)!, ...unused(d.ingredients.map((x) => x.ingredientId))].filter(Boolean).map((i) => (
                  <option key={i.id} value={i.id}>{i.name}{i.allergenIds.length ? ` (${i.allergenIds.map(allergenName).join(", ")})` : ""}</option>
                ))}
              </select>
              <label className="flex items-center gap-2 text-sm">
                <input type="checkbox" checked={!l.removable} className="h-5 w-5"
                  onChange={(e) => setD({ ...d, ingredients: d.ingredients.map((x, i) => (i === k ? { ...x, removable: !e.target.checked } : x)) })} />
                Required
              </label>
              <input type="number" min={0.01} step="any" value={l.quantity} aria-label="Amount per serving" title="Amount per serving (in the ingredient's unit)"
                onChange={(e) => setD({ ...d, ingredients: d.ingredients.map((x, i) => (i === k ? { ...x, quantity: Number(e.target.value) } : x)) })}
                className={`${input} w-24`} />
              <button aria-label="Remove ingredient" onClick={() => setD({ ...d, ingredients: d.ingredients.filter((_, i) => i !== k) })}
                className={`${btn} bg-[#3A342D]`}><Trash2 aria-hidden="true" className="h-5 w-5" /></button>
            </div>
          ))}
          {unused(d.ingredients.map((x) => x.ingredientId)).length > 0 && (
            <button onClick={() => setD({ ...d, ingredients: [...d.ingredients, { ingredientId: unused(d.ingredients.map((x) => x.ingredientId))[0].id, removable: true, quantity: 1 }] })}
              className={`${btn} self-start bg-[#3A342D]`}>+ Add ingredient</button>
          )}
        </fieldset>

        <fieldset className="flex flex-col gap-3">
          <legend className="mb-1 font-bold">Options</legend>
          <p className="text-sm text-[#8F806C]">Sizes and swaps are pick-one (the first is the default). Extras can be combined. Link what an option adds so its allergens and stock are counted.</p>
          {d.options.map((o, k) => (
            <div key={o.id ?? `new-${k}`} className="flex flex-col gap-2 rounded-xl border border-[#4A423A] p-3">
              <div className="flex flex-wrap items-center gap-2">
                <select value={o.type} aria-label="Option type" onChange={(e) => setOpt(k, { type: e.target.value as AdminOption["type"] })} className={`${input} w-28`}>
                  <option>Size</option><option>Extra</option><option>Swap</option>
                </select>
                <input value={o.name} maxLength={40} placeholder="Name" aria-label="Option name" onChange={(e) => setOpt(k, { name: e.target.value })} className={`${input} flex-1`} />
                <input type="number" step="any" value={o.delta} aria-label="Price change" title="Price change (₱)" onChange={(e) => setOpt(k, { delta: Number(e.target.value) })} className={`${input} w-28`} />
                <button aria-label="Remove option" onClick={() => setD({ ...d, options: d.options.filter((_, i) => i !== k) })} className={`${btn} bg-[#3A342D]`}>
                  <Trash2 aria-hidden="true" className="h-5 w-5" />
                </button>
              </div>
              <div className="flex flex-wrap items-center gap-2 text-sm">
                <span className="text-[#C9BBA6]">Adds:</span>
                {o.ingredients.map((l) => (
                  <span key={l.ingredientId} className="flex items-center gap-1 rounded-full bg-[#3A342D] py-1 pl-3 pr-1">
                    {menu.ingredients.find((i) => i.id === l.ingredientId)?.name}
                    <button aria-label="Remove" onClick={() => setOpt(k, { ingredients: o.ingredients.filter((x) => x.ingredientId !== l.ingredientId) })}
                      className="flex h-6 w-6 cursor-pointer items-center justify-center rounded-full bg-[#1E1A16]"><X aria-hidden="true" className="h-3 w-3" /></button>
                  </span>
                ))}
                <select value="" aria-label="Add an ingredient to this option" className="h-9 rounded-lg border border-[#4A423A] bg-[#1E1A16] px-2"
                  onChange={(e) => { if (e.target.value) setOpt(k, { ingredients: [...o.ingredients, { ingredientId: Number(e.target.value), quantity: 1 }] }); }}>
                  <option value="">+ ingredient</option>
                  {unused(o.ingredients.map((x) => x.ingredientId)).map((i) => <option key={i.id} value={i.id}>{i.name}</option>)}
                </select>
                {allergensOf(o.ingredients.map((x) => x.ingredientId)).length > 0 &&
                  <span className="font-bold text-[#FBBF24]">Contains {allergensOf(o.ingredients.map((x) => x.ingredientId)).join(", ")}</span>}
              </div>
            </div>
          ))}
          <button onClick={() => setD({ ...d, options: [...d.options, { id: null, type: "Extra", name: "", delta: 0, ingredients: [] }] })}
            className={`${btn} self-start bg-[#3A342D]`}>+ Add option</button>
        </fieldset>

        {error && <p role="alert" className="rounded-xl bg-[#7A2E1B] p-3 font-bold">{error}</p>}
        <div className="flex gap-3">
          <button onClick={onClose} className={`${btn} flex-1 bg-[#3A342D]`}>Cancel</button>
          <button disabled={busy || !d.name.trim()} onClick={save} className={`${btn} flex-1 bg-[#2F5D3A] text-white`}>{busy ? "Saving…" : "Save"}</button>
        </div>
      </div>
    </div>
  );
}

// ---------- Ingredients ----------
function Ingredients({ menu, onSaved }: { menu: AdminMenu; onSaved: () => void }) {
  const [q, setQ] = useState("");
  const [editing, setEditing] = useState<AdminIngredient | "new" | null>(null);
  const shown = menu.ingredients.filter((i) => !q || i.name.toLowerCase().includes(q.toLowerCase()));
  const allergenName = (id: number) => menu.allergens.find((a) => a.id === id)?.name ?? "";
  return (
    <section>
      <div className="mb-5 flex flex-wrap items-center gap-3">
        <button onClick={() => setEditing("new")} className={`${btn} flex items-center gap-2 bg-[#2F5D3A] text-white`}>
          <Plus aria-hidden="true" className="h-5 w-5" /> Add an ingredient
        </button>
        <input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Search" className={`${input} ml-auto w-full sm:w-72`} />
      </div>
      <p className="mb-4 text-sm text-[#8F806C]">Stock and sold-out switches are on the Inventory screen.</p>
      <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
        {shown.map((i) => (
          <button key={i.id} onClick={() => setEditing(i)} className="flex cursor-pointer flex-col gap-1 rounded-2xl bg-[#2B2621] p-4 text-left hover:bg-[#342E28]">
            <span className="font-display text-xl font-bold">{i.name}</span>
            <span className="text-sm text-[#C9BBA6]">Counted in {i.unit}</span>
            <span className={`text-sm font-bold ${i.allergenIds.length ? "text-[#FBBF24]" : "text-[#8F806C]"}`}>
              {i.allergenIds.length ? `Allergens: ${i.allergenIds.map(allergenName).join(", ")}` : "No common allergens"}
            </span>
          </button>
        ))}
      </div>
      {editing && <IngredientEditor menu={menu} ing={editing === "new" ? null : editing}
        onClose={() => setEditing(null)} onSaved={() => { setEditing(null); onSaved(); }} />}
    </section>
  );
}

function IngredientEditor({ menu, ing, onClose, onSaved }: { menu: AdminMenu; ing: AdminIngredient | null; onClose: () => void; onSaved: () => void }) {
  const [name, setName] = useState(ing?.name ?? "");
  const [unit, setUnit] = useState(ing?.unit ?? "portions");
  const [allergens, setAllergens] = useState<number[]>(ing?.allergenIds ?? []);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const save = async () => {
    setBusy(true); setError("");
    const body = { name: name.trim(), unit: unit.trim(), allergenIds: allergens };
    try {
      if (ing) await updateIngredient(ing.id, body); else await createIngredient(body);
      onSaved();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Can't reach the server. Try again.");
      setBusy(false);
    }
  };
  return (
    <div className="fixed inset-0 z-10 flex items-center justify-center bg-black/70 p-4" onClick={onClose}>
      <div role="dialog" aria-modal="true" aria-label={ing ? `Edit ${ing.name}` : "New ingredient"} onClick={(e) => e.stopPropagation()}
        className="flex max-h-full w-full max-w-lg flex-col gap-4 overflow-y-auto rounded-2xl bg-[#2B2621] p-6">
        <h2 className="font-display text-3xl font-bold">{ing ? `Edit ${ing.name}` : "New ingredient"}</h2>
        <div className="grid grid-cols-[1fr_140px] gap-3">
          <label className="flex flex-col gap-1 text-sm text-[#C9BBA6]">Name
            <input value={name} maxLength={60} onChange={(e) => setName(e.target.value)} className={input} />
          </label>
          <label className="flex flex-col gap-1 text-sm text-[#C9BBA6]">Unit
            <input value={unit} maxLength={20} onChange={(e) => setUnit(e.target.value)} className={input} />
          </label>
        </div>
        <fieldset>
          <legend className="mb-2 font-bold">Allergens it contains</legend>
          <div className="flex flex-wrap gap-2">
            {menu.allergens.map((a) => {
              const on = allergens.includes(a.id);
              return (
                <button key={a.id} aria-pressed={on} onClick={() => setAllergens(on ? allergens.filter((x) => x !== a.id) : [...allergens, a.id])}
                  className={`h-11 cursor-pointer rounded-full px-4 font-bold ${on ? "bg-[#FBBF24] text-[#2B1600]" : "bg-[#3A342D]"}`}>{a.name}</button>
              );
            })}
          </div>
          <p className="mt-2 text-sm text-[#8F806C]">Customers with these allergies are warned on every dish and extra that uses this ingredient.</p>
        </fieldset>
        {error && <p role="alert" className="rounded-xl bg-[#7A2E1B] p-3 font-bold">{error}</p>}
        <div className="flex gap-3">
          <button onClick={onClose} className={`${btn} flex-1 bg-[#3A342D]`}>Cancel</button>
          <button disabled={busy || !name.trim()} onClick={save} className={`${btn} flex-1 bg-[#2F5D3A] text-white`}>{busy ? "Saving…" : "Save"}</button>
        </div>
      </div>
    </div>
  );
}

// ---------- Table QR codes ----------
// Each code opens the ordering page with that table already picked (/?table=N).
function TableCodes() {
  const { data: tables } = useLive<Table[]>(fetchTablesNoToken, "", 60000);
  const [codes, setCodes] = useState<Record<number, string>>({});
  // NEXT_PUBLIC_SITE_URL: the customer site's address, when staff open this page from another one
  const origin = (process.env.NEXT_PUBLIC_SITE_URL ?? "").replace(/\/$/, "") || (typeof window === "undefined" ? "" : window.location.origin);
  const numbers = useMemo(() => (tables ?? []).map((t) => t.number), [tables]);

  useEffect(() => {
    let dead = false;
    Promise.all(numbers.map(async (n) => [n, await QRCode.toDataURL(`${origin}/?table=${n}`, { margin: 1, width: 360 })] as const))
      .then((pairs) => { if (!dead) setCodes(Object.fromEntries(pairs)); });
    return () => { dead = true; };
  }, [numbers, origin]);

  return (
    <section>
      <div className="mb-5 flex flex-wrap items-center gap-3 print:hidden">
        <button onClick={() => window.print()} className={`${btn} flex items-center gap-2 bg-[#F5EDE0] text-[#1E1A16]`}>
          <Printer aria-hidden="true" className="h-5 w-5" /> Print all
        </button>
        <p className="text-sm text-[#8F806C]">Put one on each table. Scanning it opens the menu with that table already chosen.</p>
      </div>
      <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-4 print:grid-cols-3">
        {numbers.map((n) => (
          <div key={n} className="flex break-inside-avoid flex-col items-center gap-2 rounded-2xl bg-white p-4 text-[#1E1A16]">
            {/* eslint-disable-next-line @next/next/no-img-element -- generated data URL, nothing for next/image to optimize */}
            {codes[n] ? <img src={codes[n]} alt={`QR code for table ${n}`} className="w-full max-w-[180px]" /> : <div className="aspect-square w-full max-w-[180px] bg-[#EFE7DA]" />}
            <div className="font-display text-2xl font-bold">Table {n}</div>
            <div className="text-center text-xs">Scan to order</div>
          </div>
        ))}
      </div>
    </section>
  );
}

const fetchTablesNoToken = () => fetchTables(null);
