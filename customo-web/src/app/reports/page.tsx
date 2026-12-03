"use client";
import { useCallback, useState } from "react";
import StaffGate, { StaffNav } from "@/components/StaffGate";
import { fetchReport, Report } from "@/lib/api";
import { useLive } from "@/lib/live";
import { money } from "@/lib/format";

export default function ReportsPage() {
  return <StaffGate><Reports /></StaffGate>;
}

const RANGES = [{ days: 1, label: "Today" }, { days: 7, label: "Last 7 days" }, { days: 30, label: "Last 30 days" }];

function Reports() {
  const [days, setDays] = useState(1);
  const fetcher = useCallback(() => fetchReport(days), [days]);
  const { data: r, failed, reload } = useLive<Report>(fetcher, "PaymentMade,OrderSubmitted", 60000);
  const fmt = (n: number) => (Number.isInteger(n) ? String(n) : n.toFixed(2));
  const maxSales = Math.max(1, ...(r?.byDay ?? []).map((d) => d.sales));

  return (
    <main className="min-h-screen bg-[#1E1A16] p-6 text-[#F5EDE0] sm:p-8">
      <StaffNav />
      <div className="mb-6 flex flex-wrap items-center justify-between gap-3">
        <h1 className="font-display text-4xl font-bold">Reports</h1>
        <div className="flex gap-2">
          {RANGES.map((x) => (
            <button key={x.days} aria-pressed={days === x.days} onClick={() => setDays(x.days)}
              className={`h-11 cursor-pointer rounded-full px-4 font-bold ${days === x.days ? "bg-[#F5EDE0] text-[#1E1A16]" : "bg-[#3A342D]"}`}>{x.label}</button>
          ))}
        </div>
      </div>
      {failed && !r && <p role="alert" className="rounded-xl bg-[#7A2E1B] p-3 font-bold">Can&apos;t reach the server. <button className="underline" onClick={reload}>Try again</button></p>}
      {!r && !failed && <p className="text-[#C9BBA6]">Loading…</p>}
      {r && (
        <>
          <p className="mb-4 text-sm text-[#8F806C]">{r.from === r.to ? r.from : `${r.from} to ${r.to}`} · Philippine time · sales count paid bills</p>
          <div className="mb-8 grid grid-cols-2 gap-3 md:grid-cols-4">
            <Stat label="Sales (paid)" value={money(r.sales)} sub={`${r.bills} ${r.bills === 1 ? "bill" : "bills"}`} />
            <Stat label="Orders" value={String(r.orders)} sub={`${r.takeOut} take-out · avg ${money(r.averageOrder)}`} />
            <Stat label="Not paid yet" value={money(r.unpaid)} tone={r.unpaid > 0 ? "warn" : ""} />
            <Stat label="Senior / PWD discounts" value={money(r.discounts)} sub={`${r.discountedBills} ${r.discountedBills === 1 ? "bill" : "bills"}`} />
            <Stat label="Allergy orders" value={String(r.allergyOrders)} />
            <Stat label="Cancelled" value={String(r.cancelled)} tone={r.cancelled > 0 ? "warn" : ""} />
            {r.byMethod.map((m) => <Stat key={m.method} label={`Paid by ${m.method}`} value={money(m.total)} sub={`${m.count} ${m.count === 1 ? "bill" : "bills"}`} />)}
          </div>

          {r.byDay.length > 1 && (
            <section className="mb-8">
              <h2 className="mb-3 font-display text-2xl font-bold">Sales by day</h2>
              <div className="flex flex-col gap-1 rounded-2xl bg-[#2B2621] p-4">
                {r.byDay.map((d) => (
                  <div key={d.date} className="grid grid-cols-[96px_1fr_110px] items-center gap-3 text-sm">
                    <span className="text-[#C9BBA6]">{new Date(d.date + "T00:00:00").toLocaleDateString([], { month: "short", day: "numeric", weekday: "short" })}</span>
                    <span className="h-5 rounded bg-[#1E1A16]">
                      <span className="block h-5 rounded bg-[#5B8DEF]" style={{ width: `${(d.sales / maxSales) * 100}%` }} />
                    </span>
                    <span className="text-right font-bold">{money(d.sales)} <span className="font-normal text-[#8F806C]">· {d.orders}</span></span>
                  </div>
                ))}
              </div>
            </section>
          )}

          <div className="grid gap-6 lg:grid-cols-2">
            <section>
              <h2 className="mb-3 font-display text-2xl font-bold">Best sellers</h2>
              {r.topDishes.length === 0 ? <p className="text-[#C9BBA6]">No orders yet.</p> : (
                <table className="w-full overflow-hidden rounded-2xl bg-[#2B2621] text-left">
                  <thead className="text-sm text-[#8F806C]"><tr><th className="p-3">Dish</th><th className="p-3 text-right">Sold</th><th className="p-3 text-right">Amount</th></tr></thead>
                  <tbody>
                    {r.topDishes.map((d) => (
                      <tr key={d.name} className="border-t border-[#3A342D]"><td className="p-3 font-bold">{d.name}</td><td className="p-3 text-right">{d.qty}</td><td className="p-3 text-right">{money(d.revenue)}</td></tr>
                    ))}
                  </tbody>
                </table>
              )}
            </section>
            <section>
              <h2 className="mb-3 font-display text-2xl font-bold">Waste</h2>
              {r.waste.length === 0 ? <p className="text-[#C9BBA6]">No waste recorded.</p> : (
                <table className="w-full overflow-hidden rounded-2xl bg-[#2B2621] text-left">
                  <thead className="text-sm text-[#8F806C]"><tr><th className="p-3">Ingredient</th><th className="p-3 text-right">Thrown away</th></tr></thead>
                  <tbody>
                    {r.waste.map((w) => (
                      <tr key={w.ingredient} className="border-t border-[#3A342D]"><td className="p-3 font-bold">{w.ingredient}</td><td className="p-3 text-right">{fmt(w.amount)} {w.unit}</td></tr>
                    ))}
                  </tbody>
                </table>
              )}
            </section>
          </div>
        </>
      )}
    </main>
  );
}

function Stat({ label, value, sub, tone = "" }: { label: string; value: string; sub?: string; tone?: "warn" | "" }) {
  return (
    <div className={`rounded-2xl p-4 ${tone === "warn" ? "bg-[#FBBF24] text-[#2B1600]" : "bg-[#2B2621]"}`}>
      <div className="text-sm font-bold opacity-80">{label}</div>
      <div className="font-display text-3xl font-bold">{value}</div>
      {sub && <div className="text-sm opacity-80">{sub}</div>}
    </div>
  );
}
