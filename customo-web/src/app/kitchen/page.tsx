"use client";
import { useEffect, useState } from "react";
import Link from "next/link";
import { BellRing, Check, Receipt, X } from "lucide-react";
import StaffGate, { StaffNav } from "@/components/StaffGate";
import {
  ackOrder, ApiError, cancelOrder, clearCall, fetchInventory, Order, releaseTable, setOrderStatus, StockItem, stockStatus,
} from "@/lib/api";
import { useLive } from "@/lib/live";
import { useTables } from "@/lib/tables";
import { useOrders } from "@/lib/orders";

export default function KitchenPage() {
  return <StaffGate><Kitchen /></StaffGate>;
}

// Re-render every 30 s so the "waiting" times stay current
function useNow(ms = 30000) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const t = setInterval(() => setNow(Date.now()), ms); return () => clearInterval(t); }, [ms]);
  return now;
}
const mins = (from: number, now: number) => Math.max(0, Math.floor((now - from) / 60000));

const NEXT: Record<string, { to: "Preparing" | "Ready" | "Served"; label: (o: Order) => string; cls: string } | undefined> = {
  New: { to: "Preparing", label: () => "Start cooking", cls: "bg-[#5B8DEF] text-[#0B1A33]" },
  Preparing: { to: "Ready", label: (o) => (o.type === "TakeOut" ? "Ready for pickup" : "Ready to serve"), cls: "bg-[#FBBF24] text-[#2B1600]" },
  Ready: { to: "Served", label: (o) => (o.type === "TakeOut" ? "Picked up" : "Served"), cls: "bg-[#2F5D3A] text-white" },
};
const STATUS_PILL: Record<string, string> = {
  New: "bg-[#3A342D] text-[#F5EDE0]", Preparing: "bg-[#5B8DEF] text-[#0B1A33]", Ready: "bg-[#FBBF24] text-[#2B1600]",
};

function Kitchen() {
  const { orders, live, dismiss, markAcked, markStatus } = useOrders();
  const { tables } = useTables(null);
  const now = useNow();
  const occupied = tables.filter((t) => t.taken);
  const calls = tables.filter((t) => t.call).sort((a, b) => (a.callAt ?? 0) - (b.callAt ?? 0));
  const { data: stock } = useLive<StockItem[]>(fetchInventory, "MenuChanged", 30000);
  const alerts = (stock ?? []).filter((i) => ["off", "out", "low"].includes(stockStatus(i))).length;
  const takeOuts = orders.filter((o) => o.type === "TakeOut").length;
  const flagged = orders.filter((o) => o.needsAck).length;
  const unread = orders.filter((o) => o.needsAck && !o.acked).length;
  const [arm, setArm] = useState<number | null>(null); // order waiting for a second tap on "Served"
  const [error, setError] = useState("");
  const [freeing, setFreeing] = useState<{ table: number; unpaid: number | null } | null>(null);
  const [cancelling, setCancelling] = useState<Order | null>(null);
  const pending = freeing === null ? 0 : orders.filter((o) => o.table === freeing.table).length;

  const run = async (what: () => Promise<unknown>, failText: string) => {
    setError("");
    try { await what(); }
    catch (e) { setError(e instanceof ApiError && e.status !== 401 ? e.message : failText); }
  };

  useEffect(() => {
    if (arm === null) return;
    const t = setTimeout(() => setArm(null), 3000);
    return () => clearTimeout(t);
  }, [arm]);

  useEffect(() => {
    if (freeing === null && cancelling === null) return;
    const onKey = (e: KeyboardEvent) => { if (e.key === "Escape") { setFreeing(null); setCancelling(null); } };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [freeing, cancelling]);

  const advance = (o: Order) => {
    const next = NEXT[o.status];
    if (!next) return;
    // Taking an order off the screen needs a second tap
    if (next.to === "Served" && arm !== o.id) { setArm(o.id); return; }
    setArm(null);
    run(async () => {
      await setOrderStatus(o.id, next.to);
      if (next.to === "Served") dismiss(o.id); else markStatus(o.id, next.to);
    }, "Could not update the order. Check the connection and try again.");
  };

  const free = (force: boolean) => {
    if (!freeing) return;
    const n = freeing.table;
    run(async () => {
      const r = await releaseTable(n, force);
      if (r.ok) setFreeing(null);
      else setFreeing({ table: n, unpaid: r.unpaid });
    }, "Could not free the table. Check the connection and try again.");
  };

  return (
    <main className="min-h-screen bg-[#1E1A16] p-6 text-[#F5EDE0] sm:p-8">
      <StaffNav extra={
        <>
          <Link href="/inventory" className={`flex h-11 items-center gap-2 rounded-full px-4 font-bold ${alerts ? "bg-[#FBBF24] text-[#2B1600]" : "bg-[#3A342D]"}`}>
            {alerts > 0 ? `${alerts} low/out` : "Stock OK"}
          </Link>
          <span className={`rounded-full px-4 py-2 font-bold ${live ? "bg-[#2F5D3A]" : "bg-[#7A2E1B]"}`}>{live ? "Live" : "Offline"}</span>
        </>
      } />
      <div className="mb-6 flex flex-wrap items-center justify-between gap-3">
        <h1 className="font-display text-4xl font-bold">Kitchen</h1>
        <div className="flex flex-wrap items-center gap-3">
          <span className="text-lg text-[#C9BBA6]">
            {orders.length} active · {takeOuts} take-out · {flagged} with allergy flags
          </span>
          {unread > 0 && (
            <span className="animate-pulse rounded-full bg-[#FBBF24] px-4 py-2 font-bold text-[#2B1600]">
              {unread} allergy {unread === 1 ? "order" : "orders"} to acknowledge
            </span>
          )}
        </div>
      </div>

      {calls.length > 0 && (
        <section aria-label="Table calls" className="mb-6 flex flex-wrap gap-2">
          {calls.map((t) => (
            <div key={t.number} className="flex items-center gap-3 rounded-2xl bg-[#5B8DEF] py-2 pl-4 pr-2 font-bold text-[#0B1A33]">
              {t.call === "Bill" ? <Receipt aria-hidden="true" className="h-5 w-5" /> : <BellRing aria-hidden="true" className="h-5 w-5" />}
              Table {t.number} {t.call === "Bill" ? "wants the bill" : "is calling a waiter"}
              {t.callAt && <span className="font-normal">· {mins(t.callAt, now)} min</span>}
              {t.call === "Bill" && <Link href="/cashier" className="rounded-xl bg-[#0B1A33] px-3 py-1.5 text-[#BFD3FF]">Open bill</Link>}
              <button onClick={() => run(() => clearCall(t.number), "Could not clear the call.")}
                className="cursor-pointer rounded-xl bg-[#0B1A33] px-3 py-1.5 text-[#BFD3FF]">Done</button>
            </div>
          ))}
        </section>
      )}

      <div className="mb-2 flex flex-wrap items-center gap-2">
        <span className="text-[#C9BBA6]">Occupied tables:</span>
        {occupied.length === 0 && <span className="text-[#C9BBA6]">none</span>}
        {occupied.map((t) => (
          <button key={t.number} onClick={() => setFreeing({ table: t.number, unpaid: null })}
            title={t.ordered ? "Ordered. Stays occupied until you free it." : "Picked on a tablet, no order yet"}
            className={`h-11 cursor-pointer rounded-full px-4 font-bold ${t.ordered ? "bg-[#3A342D]" : "border-2 border-dashed border-[#6B5D4F] bg-transparent text-[#C9BBA6]"}`}>
            <span className="flex items-center gap-1.5">
              Table {t.number}{!t.ordered && " (no order yet)"} <X aria-hidden="true" className="h-4 w-4" />
            </span>
          </button>
        ))}
      </div>
      <p className="mb-6 text-sm text-[#8F806C]">
        Tables that ordered stay occupied until you free them here. Picked tables with no order free themselves after 3 hours.
      </p>

      {error && <p role="alert" className="mb-4 rounded-xl bg-[#7A2E1B] p-3 font-bold">{error}</p>}
      {orders.length === 0 && (
        <p className="text-xl text-[#C9BBA6]">
          {live ? "All caught up. New orders appear here as soon as customers confirm them." : "Can't reach the server. This screen reconnects on its own."}
        </p>
      )}

      <div className="grid gap-5 sm:grid-cols-2 xl:grid-cols-4">
        {orders.map((o) => {
          const wait = mins(o.createdAt, now);
          const late = o.status !== "Ready" && wait >= 25 ? "text-[#FF9B7A]" : o.status !== "Ready" && wait >= 15 ? "text-[#FBBF24]" : "text-[#C9BBA6]";
          const blocked = o.needsAck && !o.acked;
          const next = NEXT[o.status];
          return (
            <article key={o.id}
              className={`flex flex-col gap-3 rounded-2xl bg-[#2B2621] p-5 ${o.needsAck ? "border-[3px] border-[#FBBF24]" : "border-[3px] border-transparent"} ${blocked ? "ring-4 ring-[#FBBF24]/40" : ""}`}>
              <div className="flex items-baseline justify-between gap-2">
                {o.type === "TakeOut" ? (
                  <h2 className="font-display text-4xl font-bold">
                    <span className="mr-2 rounded-lg bg-[#5B8DEF] px-2 py-0.5 align-middle text-base text-[#0B1A33]">TAKE-OUT</span>#{o.id}
                  </h2>
                ) : (
                  <h2 className="font-display text-4xl font-bold">Table {o.table}</h2>
                )}
                {o.type !== "TakeOut" && <span className="text-[#C9BBA6]">#{o.id}</span>}
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <span className={`rounded-full px-3 py-1 text-sm font-bold ${STATUS_PILL[o.status] ?? ""}`}>{o.status}</span>
                <span className={`font-bold ${late}`}>
                  {new Date(o.createdAt).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" })} · {wait} min
                </span>
                {o.paid && <span className="rounded-full bg-[#2F5D3A] px-3 py-1 text-sm font-bold">Paid</span>}
              </div>
              {o.type === "TakeOut" && <div className="rounded-xl bg-[#1F3157] p-2 text-center font-bold text-[#BFD3FF]">Pack to go</div>}
              {o.needsAck ? (
                <div className="flex flex-col gap-2 rounded-xl bg-[#FBBF24] p-3 text-[#2B1600]">
                  <div className="text-sm font-bold">ALLERGY - CHECK BEFORE COOKING</div>
                  {o.allergies.length > 0 && <div className="text-2xl font-bold">{o.allergies.join(" · ")}</div>}
                  {o.allergyNote && <div className="rounded-lg bg-[#FFF3C4] p-2 text-lg font-bold">Note: {o.allergyNote}</div>}
                  {o.acked ? (
                    <div className="flex items-center gap-1 text-sm font-bold"><Check aria-hidden="true" className="h-4 w-4" strokeWidth={3} /> Acknowledged</div>
                  ) : (
                    <button onClick={() => run(async () => { await ackOrder(o.id); markAcked(o.id); }, "Could not acknowledge the allergy. Check the connection and try again.")}
                      className="h-12 cursor-pointer rounded-lg bg-[#2B1600] text-lg font-bold text-[#FBBF24]">
                      I read the allergy - acknowledge
                    </button>
                  )}
                </div>
              ) : (
                <div className="rounded-xl bg-[#3A342D] p-3 text-[#C9BBA6]">No allergies flagged</div>
              )}
              {o.items.map((i, k) => (
                <div key={k}>
                  <div className="text-2xl font-bold">
                    {i.qty}× {i.name}
                    {i.conflict && <span className="ml-2 rounded bg-[#FBBF24] px-2 py-0.5 align-middle text-sm text-[#2B1600]">matches allergy</span>}
                  </div>
                  {i.removed.length > 0 && <div className="text-xl font-bold uppercase text-[#FF9B7A]">No {i.removed.join(", no ")}</div>}
                  {i.opts.length > 0 && <div className="text-lg text-[#C9BBA6]">+ {i.opts.join(", + ")}</div>}
                </div>
              ))}
              <div className="mt-auto flex flex-col gap-2">
                {next && (
                  <button onClick={() => advance(o)} disabled={blocked}
                    className={`h-14 cursor-pointer rounded-xl text-lg font-bold disabled:cursor-not-allowed disabled:bg-[#3A342D] disabled:text-[#8F806C] ${arm === o.id ? "bg-[#F5EDE0] text-[#1E1A16]" : next.cls}`}>
                    {blocked ? "Acknowledge the allergy first" : arm === o.id ? "Tap again to confirm" : next.label(o)}
                  </button>
                )}
                {!o.paid && (
                  <button onClick={() => setCancelling(o)} className="cursor-pointer self-end text-sm text-[#C9BBA6] underline">Cancel order</button>
                )}
              </div>
            </article>
          );
        })}
      </div>

      {freeing && (
        <Dialog title={`Free table ${freeing.table}?`} onClose={() => setFreeing(null)}>
          <p className="text-[#C9BBA6]">The table becomes available right away, and new customers can pick it.</p>
          {pending > 0 && (
            <p className="rounded-xl bg-[#FBBF24] p-3 font-bold text-[#2B1600]">
              Table {freeing.table} still has {pending} active {pending === 1 ? "order" : "orders"} in the kitchen.
            </p>
          )}
          {freeing.unpaid !== null && (
            <p role="alert" className="rounded-xl bg-[#7A2E1B] p-3 font-bold">
              Table {freeing.table} hasn&apos;t paid ₱{freeing.unpaid.toFixed(2)} yet. Take payment at the cashier, or free it anyway.
            </p>
          )}
          <div className="flex gap-3">
            <button autoFocus onClick={() => setFreeing(null)} className="h-14 flex-1 cursor-pointer rounded-xl bg-[#3A342D] text-lg font-bold">Cancel</button>
            {freeing.unpaid !== null ? (
              <button onClick={() => free(true)} className="h-14 flex-1 cursor-pointer rounded-xl bg-[#B93A1B] text-lg font-bold text-white">Free anyway</button>
            ) : (
              <button onClick={() => free(false)} className="h-14 flex-1 cursor-pointer rounded-xl bg-[#B93A1B] text-lg font-bold text-white">Free table</button>
            )}
          </div>
        </Dialog>
      )}

      {cancelling && <CancelDialog order={cancelling} onClose={() => setCancelling(null)}
        onDone={(id) => { dismiss(id); setCancelling(null); }} />}
    </main>
  );
}

function Dialog({ title, onClose, children }: { title: string; onClose: () => void; children: React.ReactNode }) {
  return (
    <div className="fixed inset-0 z-10 flex items-center justify-center bg-black/70 p-4" onClick={onClose}>
      <div role="dialog" aria-modal="true" aria-label={title} onClick={(e) => e.stopPropagation()}
        className="flex w-full max-w-md flex-col gap-4 rounded-2xl bg-[#2B2621] p-7">
        <h2 className="font-display text-3xl font-bold">{title}</h2>
        {children}
      </div>
    </div>
  );
}

const REASONS = ["Customer changed their mind", "Out of an ingredient", "Duplicate order", "Customer left"];
function CancelDialog({ order, onClose, onDone }: { order: Order; onClose: () => void; onDone: (id: number) => void }) {
  const [reason, setReason] = useState(REASONS[0]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const go = async () => {
    setBusy(true); setError("");
    try { await cancelOrder(order.id, { reason }); onDone(order.id); }
    catch (e) { setError(e instanceof ApiError ? e.message : "Can't reach the server. Try again."); setBusy(false); }
  };
  return (
    <Dialog title={`Cancel order #${order.id}?`} onClose={onClose}>
      <p className="text-[#C9BBA6]">The order leaves the kitchen screen and its ingredients go back into stock.</p>
      <div className="flex flex-col gap-2">
        {REASONS.map((r) => (
          <button key={r} aria-pressed={reason === r} onClick={() => setReason(r)}
            className={`h-12 cursor-pointer rounded-xl px-4 text-left font-bold ${reason === r ? "bg-[#F5EDE0] text-[#1E1A16]" : "bg-[#3A342D]"}`}>{r}</button>
        ))}
      </div>
      {error && <p role="alert" className="rounded-xl bg-[#7A2E1B] p-3 font-bold">{error}</p>}
      <div className="flex gap-3">
        <button autoFocus onClick={onClose} className="h-14 flex-1 cursor-pointer rounded-xl bg-[#3A342D] text-lg font-bold">Keep it</button>
        <button disabled={busy} onClick={go} className="h-14 flex-1 cursor-pointer rounded-xl bg-[#B93A1B] text-lg font-bold text-white disabled:opacity-50">Cancel order</button>
      </div>
    </Dialog>
  );
}
