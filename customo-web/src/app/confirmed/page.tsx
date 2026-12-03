"use client";
import { useCallback, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { ChevronLeft } from "lucide-react";
import { CallButton } from "@/components/Header";
import { ApiError, cancelOrder, OrderStatus, Track, trackOrder } from "@/lib/api";
import { LangToggle, useT } from "@/lib/i18n";
import { useLive } from "@/lib/live";
import { peso, useStore } from "@/lib/store";

const STEPS: OrderStatus[] = ["New", "Preparing", "Ready", "Served"];

export default function Confirmed() {
  const { s, d, ready } = useStore();
  const { t, ta } = useT();
  const router = useRouter();
  const o = s.last;

  // Follow this party's orders; the API announces every status change
  const placedKey = s.placed.map((p) => `${p.id}:${p.key}`).join(",");
  const fetcher = useCallback(async () => {
    const list = placedKey ? placedKey.split(",").map((x) => { const [id, key] = x.split(":"); return { id: Number(id), key }; }) : [];
    const rows = await Promise.all(list.map((p) => trackOrder(p.id, p.key).catch(() => null)));
    return rows.filter((r): r is Track => r !== null).sort((a, b) => a.id - b.id);
  }, [placedKey]);
  const { data: tracks, reload } = useLive<Track[]>(fetcher, "OrderStatus", 20000);

  if (!ready) return null;
  if (!o) return <main className="p-10 text-center"><Link href="/" className="btn btn-primary inline-flex">{t("Start an order")}</Link></main>;
  const takeOut = o.type === "TakeOut";

  // New customer on this device: clear this order's details and go back to the start
  const startOver = () => { d({ t: "reset" }); router.push("/"); };

  return (
    <main className="flex min-h-screen items-center justify-center p-6">
      <div className="flex w-full max-w-lg flex-col items-center gap-4 rounded-2xl border border-line bg-white p-9">
        <LangToggle className="self-end" />
        <svg width="72" height="72" viewBox="0 0 72 72" aria-hidden="true"><circle cx="36" cy="36" r="34" fill="#1F6B3A" /><path d="M21 37l10 10 20-22" fill="none" stroke="#fff" strokeWidth="6" strokeLinecap="round" strokeLinejoin="round" /></svg>
        <h1 className="text-center font-display text-4xl font-bold">{t("Order sent to the kitchen")}</h1>
        {takeOut ? (
          <div className="flex flex-col items-center">
            <span className="text-mute">{t("Take-out · your order number")}</span>
            <span className="font-display text-6xl font-bold text-tomato">#{o.id}</span>
            <span className="text-mute">{t("We'll call this number when it's packed.")}</span>
          </div>
        ) : (
          <p className="text-mute">{t("Order #{id} · Table {table}", { id: o.id, table: o.table ?? "" })}</p>
        )}
        <ul className="w-full border-y border-line py-3">
          {(o.items ?? []).map((i, k) => <li key={k} className="py-1"><b>{i.qty}× {i.name}</b>{(i.removed ?? []).length > 0 && <span className="text-sm text-mute"> · {t("No {name}", { name: i.removed.join(", ").toLowerCase() })}</span>}{(i.opts ?? []).length > 0 && <span className="text-sm text-mute"> · {i.opts.join(", ")}</span>}</li>)}
        </ul>
        <div className="flex w-full justify-between text-2xl font-bold"><span>{t("Total")}</span><span>{peso(o.total)}</span></div>
        {o.needsAck && (
          <div className="w-full rounded-xl bg-honey p-3 text-honeyink">
            {(o.allergies ?? []).length > 0 && <>{t("Allergies sent to the kitchen:")} <b>{o.allergies.map(ta).join(", ")}</b></>}
            {o.allergyNote && <div>{t("Your note:")} <b>{o.allergyNote}</b></div>}
            <div className="mt-1 text-sm">{t("A cook confirms your allergies before your food is finished.")}</div>
          </div>
        )}

        {(tracks?.length ?? 0) > 0 && (
          <section className="w-full" aria-live="polite">
            <h2 className="mb-2 font-bold">{t("Your orders")}</h2>
            <ul className="flex flex-col gap-2">
              {tracks!.map((tr) => <TrackRow key={tr.id} tr={tr} orderKey={s.placed.find((p) => p.id === tr.id)?.key ?? ""} onChanged={reload} />)}
            </ul>
          </section>
        )}

        {!takeOut && (
          <div className="grid w-full grid-cols-2 gap-2">
            <CallButton kind="Waiter" className="btn h-14" />
            <CallButton kind="Bill" className="btn h-14" />
          </div>
        )}
        <Link href="/menu" className="btn btn-primary w-full">{takeOut ? t("Order more (gets a new number)") : t("Order more for Table {n}", { n: o.table ?? "" })}</Link>
        <button className="btn h-14 w-full text-lg" onClick={startOver}>
          <ChevronLeft aria-hidden="true" className="mr-1 h-5 w-5" /> {t("Back to start (new order)")}
        </button>
      </div>
    </main>
  );
}

function TrackRow({ tr, orderKey, onChanged }: { tr: Track; orderKey: string; onChanged: () => void }) {
  const { t } = useT();
  const [asking, setAsking] = useState(false);
  const [error, setError] = useState("");
  const takeOut = tr.type === "TakeOut";
  const label: Record<OrderStatus, string> = {
    New: t("Received"), Preparing: t("Cooking"), Ready: takeOut ? t("Ready for pickup!") : t("Ready"),
    Served: takeOut ? t("Picked up") : t("Served"), Cancelled: t("Cancelled"),
  };
  const step = STEPS.indexOf(tr.status);
  const cancel = async () => {
    setError("");
    try { await cancelOrder(tr.id, { key: orderKey }); setAsking(false); onChanged(); }
    catch (e) { setError(e instanceof ApiError ? e.message : t("Can't reach the server. Please try again.")); }
  };
  return (
    <li className={`rounded-xl border p-3 ${tr.status === "Ready" ? "border-leaf bg-[#EAF5EC]" : "border-line"}`}>
      <div className="flex items-center justify-between gap-2">
        <span className="font-bold">#{tr.id}</span>
        <span className={`rounded-full px-3 py-1 text-sm font-bold ${tr.status === "Cancelled" ? "bg-[#EFE7DA] text-mute" : tr.status === "Ready" ? "bg-leaf text-white" : "bg-ink text-cream"}`}>
          {label[tr.status]}
        </span>
      </div>
      {step >= 0 && (
        <div className="mt-2 grid grid-cols-4 gap-1" aria-hidden="true">
          {STEPS.map((x, i) => <span key={x} className={`h-1.5 rounded-full ${i <= step ? "bg-leaf" : "bg-line"}`} />)}
        </div>
      )}
      {tr.paid && <div className="mt-1 text-sm text-leaf">{t("Paid")}</div>}
      {tr.status === "New" && orderKey && (
        asking ? (
          <div className="mt-2 flex flex-wrap items-center gap-2">
            <span className="font-bold">{t("Cancel this order?")}</span>
            <button className="btn h-10 border-tomato text-tomato" onClick={cancel}>{t("Yes, cancel")}</button>
            <button className="btn h-10" onClick={() => setAsking(false)}>{t("Keep it")}</button>
          </div>
        ) : (
          <button className="mt-1 text-sm text-mute underline" onClick={() => setAsking(true)}>{t("Cancel order")}</button>
        )
      )}
      {error && <p role="alert" className="mt-1 text-sm font-bold text-tomato">{error}</p>}
    </li>
  );
}
