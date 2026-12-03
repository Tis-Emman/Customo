"use client";
import { useEffect, useMemo, useState } from "react";
import { Printer, Receipt as ReceiptIcon, X } from "lucide-react";
import StaffGate, { StaffNav } from "@/components/StaffGate";
import ReceiptView from "@/components/ReceiptView";
import {
  ApiError, Bill, DiscountType, fetchOpenBills, fetchPayments, fetchReceipt, OpenBill, payBill, PaymentRow, PayMethod, quoteBill, Receipt,
} from "@/lib/api";
import { useLive } from "@/lib/live";
import { money, timeOf } from "@/lib/format";

const EVENTS = "OrderSubmitted,OrderUpdated,OrderCompleted,PaymentMade,TablesChanged";

export default function CashierPage() {
  return <StaffGate><Cashier /></StaffGate>;
}

function Cashier() {
  const { data: bills, failed, live } = useLive<OpenBill[]>(fetchOpenBills, EVENTS, 15000);
  const { data: payments, reload: reloadPayments } = useLive<PaymentRow[]>(fetchPayments, "PaymentMade", 30000);
  const [openId, setOpenId] = useState<string | null>(null);
  const [receipt, setReceipt] = useState<Receipt | null>(null);
  const open = bills?.find((b) => b.id === openId) ?? null;

  const reprint = async (id: number) => { try { setReceipt(await fetchReceipt(id)); } catch { /* shown as nothing happening */ } };

  return (
    <>
      <main className="min-h-screen bg-[#1E1A16] p-6 text-[#F5EDE0] print:hidden sm:p-8">
        <StaffNav extra={<span className={`rounded-full px-4 py-2 font-bold ${live ? "bg-[#2F5D3A]" : "bg-[#7A2E1B]"}`}>{live ? "Live" : "Offline"}</span>} />
        <h1 className="mb-6 font-display text-4xl font-bold">Cashier</h1>
        <div className="grid gap-6 lg:grid-cols-[360px_1fr]">
          <section aria-label="Open bills" className="flex flex-col gap-3">
            <h2 className="font-display text-2xl font-bold">Open bills</h2>
            {failed && !bills && <p role="alert" className="rounded-xl bg-[#7A2E1B] p-3 font-bold">Can&apos;t reach the server.</p>}
            {bills?.length === 0 && <p className="text-[#C9BBA6]">Nothing to pay right now.</p>}
            {(bills ?? []).map((b) => (
              <button key={b.id} onClick={() => setOpenId(b.id)} aria-pressed={openId === b.id}
                className={`flex cursor-pointer flex-col gap-1 rounded-2xl p-4 text-left ${openId === b.id ? "bg-[#F5EDE0] text-[#1E1A16]" : "bg-[#2B2621] hover:bg-[#342E28]"}`}>
                <span className="flex items-center justify-between gap-2">
                  <span className="font-display text-2xl font-bold">{b.label}</span>
                  <span className="text-xl font-bold">{money(b.subtotal)}</span>
                </span>
                <span className="flex flex-wrap gap-2 text-sm">
                  <span>{b.orders.length} {b.orders.length === 1 ? "order" : "orders"}</span>
                  {b.call === "Bill" && <span className="rounded-full bg-[#5B8DEF] px-2 font-bold text-[#0B1A33]">Asked for the bill</span>}
                  {!b.allServed && <span className="rounded-full bg-[#3A342D] px-2 text-[#C9BBA6]">still in the kitchen</span>}
                </span>
              </button>
            ))}
          </section>

          <section aria-label="Bill">
            {open ? (
              <BillPanel key={open.id} bill={open} onPaid={(r) => { setReceipt(r); setOpenId(null); reloadPayments(); }} />
            ) : (
              <div className="flex h-full min-h-48 items-center justify-center rounded-2xl border-2 border-dashed border-[#3A342D] p-8 text-center text-[#8F806C]">
                Pick a bill on the left.
              </div>
            )}
          </section>
        </div>

        <section className="mt-10">
          <h2 className="mb-3 font-display text-2xl font-bold">Paid today</h2>
          {!payments?.length && <p className="text-[#C9BBA6]">No payments yet today.</p>}
          <ul className="divide-y divide-[#3A342D] rounded-2xl bg-[#2B2621]">
            {(payments ?? []).map((p) => (
              <li key={p.id} className="flex flex-wrap items-center gap-x-4 gap-y-1 px-4 py-3">
                <span className="w-16 text-sm text-[#8F806C]">{timeOf(p.at)}</span>
                <span className="flex-1 font-bold">#{p.id} · {p.table ? `Table ${p.table}` : `Take-out #${p.orders[0]}`}</span>
                <span className="text-sm text-[#C9BBA6]">{p.method}{p.discount !== "None" ? ` · ${p.discount === "Pwd" ? "PWD" : "Senior"}` : ""}</span>
                <span className="w-28 text-right font-bold">{money(p.total)}</span>
                <button onClick={() => reprint(p.id)} className="flex h-10 cursor-pointer items-center gap-1 rounded-xl bg-[#3A342D] px-3 text-sm font-bold">
                  <ReceiptIcon aria-hidden="true" className="h-4 w-4" /> Receipt
                </button>
              </li>
            ))}
          </ul>
        </section>
      </main>

      {receipt && (
        <div className="fixed inset-0 z-20 flex items-center justify-center bg-black/70 p-4 print:static print:block print:bg-white print:p-0" onClick={() => setReceipt(null)}>
          <div role="dialog" aria-modal="true" aria-label="Receipt" onClick={(e) => e.stopPropagation()}
            className="flex max-h-full flex-col gap-3 overflow-y-auto rounded-2xl bg-[#2B2621] p-4 print:overflow-visible print:bg-white print:p-0">
            <ReceiptView r={receipt} />
            <div className="flex gap-2 print:hidden">
              <button onClick={() => window.print()} className="flex h-12 flex-1 cursor-pointer items-center justify-center gap-2 rounded-xl bg-[#F5EDE0] font-bold text-[#1E1A16]">
                <Printer aria-hidden="true" className="h-5 w-5" /> Print
              </button>
              <button onClick={() => setReceipt(null)} className="flex h-12 flex-1 cursor-pointer items-center justify-center gap-2 rounded-xl bg-[#3A342D] font-bold text-[#F5EDE0]">
                <X aria-hidden="true" className="h-5 w-5" /> Close
              </button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}

function BillPanel({ bill, onPaid }: { bill: OpenBill; onPaid: (r: Receipt) => void }) {
  const [skip, setSkip] = useState<number[]>([]);   // orders left off this bill
  const [discount, setDiscount] = useState<DiscountType>("None");
  const [persons, setPersons] = useState(1);
  const [guests, setGuests] = useState(1);
  const [method, setMethod] = useState<PayMethod>("Cash");
  const [tendered, setTendered] = useState("");
  const [reference, setReference] = useState("");
  const [quote, setQuote] = useState<Bill | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const ids = useMemo(() => bill.orders.map((o) => o.id).filter((id) => !skip.includes(id)), [bill.orders, skip]);
  const idsKey = ids.join(",");
  const personsUsed = discount === "None" ? 0 : persons;

  useEffect(() => {
    let dead = false;
    if (!idsKey) return;
    quoteBill({ orderIds: idsKey.split(",").map(Number), discountType: discount, discountPersons: personsUsed, guests })
      .then((q) => { if (!dead) { setQuote(q); setError(""); } })
      .catch((e) => { if (!dead) { setQuote(null); setError(e instanceof ApiError ? e.message : "Can't reach the server."); } });
    return () => { dead = true; };
  }, [idsKey, discount, personsUsed, guests]);

  const total = ids.length ? quote?.total ?? null : 0;
  const cash = Number(tendered);
  const cashOk = method !== "Cash" || (tendered.trim() !== "" && Number.isFinite(cash) && total !== null && cash >= total);

  const pay = async () => {
    if (!ids.length || total === null) return;
    setBusy(true); setError("");
    try {
      onPaid(await payBill({
        orderIds: ids, discountType: discount, discountPersons: personsUsed, guests, method,
        tendered: method === "Cash" ? cash : total, reference: reference.trim() || null,
      }));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Can't reach the server. Try again.");
      setBusy(false);
    }
  };

  const pill = (on: boolean) => `h-12 cursor-pointer rounded-xl px-4 font-bold ${on ? "bg-[#F5EDE0] text-[#1E1A16]" : "bg-[#3A342D]"}`;
  const input = "h-12 rounded-xl border border-[#4A423A] bg-[#1E1A16] px-3 text-lg text-[#F5EDE0] placeholder:text-[#8F806C]";
  const stepper = (value: number, set: (n: number) => void, min: number, max: number, label: string) => (
    <div className="flex items-center gap-1">
      <button aria-label={`Fewer ${label}`} disabled={value <= min} onClick={() => set(value - 1)} className="h-12 w-12 cursor-pointer rounded-xl bg-[#3A342D] text-2xl disabled:opacity-40">−</button>
      <span className="w-10 text-center text-xl font-bold" aria-label={`${value} ${label}`}>{value}</span>
      <button aria-label={`More ${label}`} disabled={value >= max} onClick={() => set(value + 1)} className="h-12 w-12 cursor-pointer rounded-xl bg-[#3A342D] text-2xl disabled:opacity-40">+</button>
    </div>
  );

  return (
    <div className="flex flex-col gap-5 rounded-2xl bg-[#2B2621] p-6">
      <h2 className="font-display text-3xl font-bold">{bill.label}</h2>

      <div className="flex flex-col gap-3">
        {bill.orders.map((o) => {
          const on = !skip.includes(o.id);
          return (
            <div key={o.id} className={`rounded-xl border p-3 ${on ? "border-[#4A423A]" : "border-dashed border-[#3A342D] opacity-50"}`}>
              <label className="flex cursor-pointer items-center justify-between gap-3 font-bold">
                <span className="flex items-center gap-2">
                  {bill.orders.length > 1 && (
                    <input type="checkbox" checked={on} className="h-5 w-5"
                      onChange={() => setSkip((s) => (on ? [...s, o.id] : s.filter((x) => x !== o.id)))} />
                  )}
                  Order #{o.id} · {timeOf(o.createdAt)} · {o.status}
                </span>
                <span>{money(o.total)}</span>
              </label>
              <ul className="mt-1 text-[#C9BBA6]">
                {o.items.map((i, k) => (
                  <li key={k} className="flex justify-between gap-2">
                    <span>{i.qty}× {i.name}{i.opts.length ? ` (+ ${i.opts.join(", ")})` : ""}</span>
                    <span>{money(i.unitPrice * i.qty)}</span>
                  </li>
                ))}
              </ul>
            </div>
          );
        })}
      </div>

      <fieldset className="flex flex-col gap-3">
        <legend className="mb-2 font-bold">Discount</legend>
        <div className="flex flex-wrap gap-2">
          {(["None", "Senior", "Pwd"] as const).map((d) => (
            <button key={d} aria-pressed={discount === d} className={pill(discount === d)}
              onClick={() => { setDiscount(d); if (d !== "None" && guests < persons) setGuests(persons); }}>
              {d === "None" ? "No discount" : d === "Pwd" ? "PWD" : "Senior Citizen"}
            </button>
          ))}
        </div>
        {discount !== "None" && (
          <div className="flex flex-wrap items-center gap-6">
            <div><div className="mb-1 text-sm text-[#C9BBA6]">Guests sharing the bill</div>{stepper(guests, (n) => { setGuests(n); if (persons > n) setPersons(n); }, 1, 50, "guests")}</div>
            <div><div className="mb-1 text-sm text-[#C9BBA6]">{discount === "Pwd" ? "PWDs" : "Senior citizens"} with ID</div>{stepper(persons, setPersons, 1, guests, "discounted guests")}</div>
            <p className="text-sm text-[#8F806C]">Check each ID. Their share of the bill is VAT-exempt, then 20% off.</p>
          </div>
        )}
      </fieldset>

      {quote && ids.length > 0 && (
        <div className="flex flex-col gap-1 rounded-xl bg-[#1E1A16] p-4">
          <div className="flex justify-between"><span>Subtotal</span><span>{money(quote.subtotal)}</span></div>
          {quote.discountType !== "None" && (
            <>
              {quote.vatExempt > 0 && <div className="flex justify-between text-[#8FD19E]"><span>Less VAT on discounted share</span><span>−{money(quote.vatExempt)}</span></div>}
              <div className="flex justify-between text-[#8FD19E]"><span>Less 20% discount</span><span>−{money(quote.discount)}</span></div>
            </>
          )}
          <div className="mt-1 flex justify-between font-display text-3xl font-bold"><span>Total</span><span>{money(quote.total)}</span></div>
        </div>
      )}

      <fieldset className="flex flex-col gap-3">
        <legend className="mb-2 font-bold">Payment</legend>
        <div className="flex flex-wrap gap-2">
          {(["Cash", "Card", "GCash"] as const).map((m) => (
            <button key={m} aria-pressed={method === m} className={pill(method === m)} onClick={() => setMethod(m)}>{m}</button>
          ))}
        </div>
        {method === "Cash" ? (
          <div className="flex flex-wrap items-center gap-2">
            <input type="number" inputMode="decimal" min={0} step="any" value={tendered} onChange={(e) => setTendered(e.target.value)}
              placeholder="Cash received" aria-label="Cash received" className={`${input} w-44`} />
            {total !== null && [total, ...[100, 500, 1000].filter((n) => n > total)].slice(0, 3).map((n) => (
              <button key={n} onClick={() => setTendered(String(n))} className="h-12 cursor-pointer rounded-xl bg-[#3A342D] px-3 font-bold">
                {n === total ? "Exact" : money(n)}
              </button>
            ))}
            {cashOk && total !== null && tendered && <span className="text-xl font-bold text-[#8FD19E]">Change {money(cash - total)}</span>}
          </div>
        ) : (
          <input value={reference} onChange={(e) => setReference(e.target.value)} maxLength={60}
            placeholder={method === "GCash" ? "GCash reference no." : "Card slip / approval no. (optional)"} className={input} />
        )}
      </fieldset>

      {error && <p role="alert" className="rounded-xl bg-[#7A2E1B] p-3 font-bold">{error}</p>}
      <button disabled={busy || !ids.length || total === null || !cashOk} onClick={pay}
        className="h-14 cursor-pointer rounded-xl bg-[#2F5D3A] text-lg font-bold text-white disabled:cursor-not-allowed disabled:opacity-40">
        {busy ? "Saving…" : total !== null ? `Mark paid · ${money(total)}` : "Mark paid"}
      </button>
      {!bill.allServed && <p className="text-sm text-[#8F806C]">Some orders are still in the kitchen. They can be paid now and served after.</p>}
    </div>
  );
}
