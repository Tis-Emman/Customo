"use client";
import type { Receipt } from "@/lib/api";
import { dateTimeOf, money, RESTAURANT } from "@/lib/format";

const DISCOUNT: Record<string, string> = { Senior: "Senior Citizen", Pwd: "PWD" };

// A printable receipt. It is an acknowledgment receipt for the customer, not a BIR official receipt.
export default function ReceiptView({ r }: { r: Receipt }) {
  const b = r.bill;
  const row = (label: string, value: string, strong = false) => (
    <div className={`flex justify-between ${strong ? "text-lg font-bold" : ""}`}><span>{label}</span><span>{value}</span></div>
  );
  return (
    <div className="mx-auto w-full max-w-[340px] bg-white p-5 font-mono text-sm text-black">
      <div className="text-center">
        <div className="text-lg font-bold">{RESTAURANT}</div>
        <div>Receipt #{r.id}</div>
        <div>{dateTimeOf(r.at)}</div>
        <div>{r.table ? `Table ${r.table}` : "Take-out"} · Order{r.orderIds.length > 1 ? "s" : ""} #{r.orderIds.join(", #")}</div>
      </div>
      <hr className="my-3 border-dashed border-black" />
      {r.lines.map((l, i) => (
        <div key={i} className="mb-1">
          <div className="flex justify-between"><span>{l.qty} × {l.name}</span><span>{money(l.amount)}</span></div>
          {l.notes.length > 0 && <div className="pl-4 text-xs">{l.notes.join(", ")}</div>}
          {l.qty > 1 && <div className="pl-4 text-xs">@ {money(l.unitPrice)}</div>}
        </div>
      ))}
      <hr className="my-3 border-dashed border-black" />
      {row("Subtotal", money(b.subtotal))}
      {b.discountType !== "None" && (
        <>
          {row(`${DISCOUNT[b.discountType]} (${b.discountPersons} of ${b.guests})`, "")}
          {b.vatExempt > 0 && row("  Less VAT", `-${money(b.vatExempt)}`)}
          {row("  Less 20% discount", `-${money(b.discount)}`)}
        </>
      )}
      {row("TOTAL", money(b.total), true)}
      <hr className="my-3 border-dashed border-black" />
      {row(r.method === "Cash" ? "Cash" : r.method, money(r.tendered))}
      {r.method === "Cash" && row("Change", money(r.change))}
      {r.reference && row("Ref", r.reference)}
      <hr className="my-3 border-dashed border-black" />
      {b.vat > 0 || b.vatableSales > 0 ? (
        <>
          {row("VATable sales", money(b.vatableSales))}
          {row("VAT (12%)", money(b.vat))}
          {b.discountType !== "None" && row("VAT-exempt sales", money(b.discountableShare - b.vatExempt))}
        </>
      ) : null}
      <p className="mt-3 text-center text-xs">Thank you! This is an acknowledgment receipt, not an official receipt.</p>
    </div>
  );
}
