"use client";
import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import Header, { NeedsSession } from "@/components/Header";
import { conflicts, lineIssue, peso, total, unit, useStore, where } from "@/lib/store";
import { ApiError, fetchMenu, postOrder } from "@/lib/api";
import { useLive } from "@/lib/live";
import { useT } from "@/lib/i18n";
import type { Dish } from "@/lib/menu";

export default function ReviewPage() {
  return <NeedsSession><Review /></NeedsSession>;
}

function Review() {
  const { s, d } = useStore();
  const { t, ta, list } = useT();
  const router = useRouter();
  const { data: dishes, reload } = useLive<Dish[]>(fetchMenu, "MenuChanged", 30000);
  const flagged = s.cart.filter((l) => conflicts(l.dish, s.allergies, l.removed, l.opts).length).length;
  const issues = s.cart.filter((l) => lineIssue(l, dishes)).length;

  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [lostTable, setLostTable] = useState(false);

  const confirm = async () => {
    setBusy(true); setError(""); setLostTable(false);
    try {
      const takeOut = s.mode === "TakeOut";
      const order = await postOrder({
        type: takeOut ? "TakeOut" : "DineIn",
        table: takeOut ? null : s.table, tableToken: takeOut ? null : s.tableToken, allergies: s.allergies,
        allergyNote: s.note.trim() || null,
        items: s.cart.map((l) => ({ menuItemId: l.dish.id, quantity: l.qty, optionIds: l.opts.map((o) => o.id), removedIngredientIds: l.removed.map((i) => i.id) })),
      });
      d({ t: "done", order });
      router.push("/confirmed");
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        // Sold out, taken off the menu, or the table is no longer held: the API says exactly what happened
        setError(e.message);
        setLostTable(e.message.includes("no longer reserved"));
        reload();
      } else {
        setError(t("We couldn't send your order. Check the connection and try again."));
      }
      setBusy(false);
    }
  };

  return (
    <>
      <Header back="/menu" />
      <main className="mx-auto grid max-w-5xl gap-6 p-6 lg:grid-cols-[1fr_340px]">
        <h1 className="font-display text-4xl font-bold lg:col-span-2">{t("Review your order")} <span className="text-2xl font-normal text-mute">· {where(s, t)}</span></h1>
        <section className="flex flex-col gap-3">
          {s.cart.length === 0 && <p className="text-mute">{t("Your order is empty.")} <Link href="/menu" className="font-bold text-tomato underline">{t("Back to the menu")}</Link></p>}
          {s.cart.map((l) => {
            const hit = conflicts(l.dish, s.allergies, l.removed, l.opts);
            const issue = lineIssue(l, dishes, t);
            return (
              <div key={l.key} className={`flex justify-between gap-4 rounded-2xl p-4 ${issue ? "border-2 border-tomato bg-[#FFF1EC]" : hit.length ? "border-2 border-honeyedge bg-[#FFF7E0]" : "border border-line bg-white"}`}>
                <div>
                  <div className="font-display text-xl font-semibold">{l.qty}× {l.dish.name}</div>
                  {l.removed.map((i) => <div key={i.id} className="text-sm font-bold text-honeyink">{t("No {name}", { name: i.name.toLowerCase() })}</div>)}
                  {l.opts.map((o) => <div key={o.id} className="text-sm text-mute">{o.type === "Extra" ? "+ " : ""}{o.name}</div>)}
                  {hit.length > 0 && <div className="mt-1 font-bold text-honeyink">{t("Contains {list}. Matches your allergy.", { list: list(hit) })}</div>}
                  {issue && <div className="mt-1 font-bold text-tomato">{issue}</div>}
                </div>
                <div className="flex flex-col items-end gap-2">
                  <b className="text-xl">{peso(unit(l) * l.qty)}</b>
                  <button className="btn" onClick={() => d({ t: "remove", key: l.key })}>{t("Remove")}</button>
                </div>
              </div>
            );
          })}
        </section>
        <aside className="flex h-fit flex-col gap-4 rounded-2xl border border-line bg-white p-6">
          <div>
            <div className="text-sm text-mute">{t("My allergies")}</div>
            <div className="flex items-center justify-between gap-2"><b>{s.allergies.map(ta).join(", ") || t("None")}</b><Link href="/allergies" className="btn">{t("Change")}</Link></div>
            {s.note.trim() && <p className="mt-1 text-sm"><span className="text-mute">{t("Note for the kitchen:")}</span> {s.note.trim()}</p>}
          </div>
          {flagged > 0 && (
            <div className="rounded-xl bg-honey p-3 font-bold text-honeyink">
              {t(flagged > 1 ? "{n} items match your allergies. Please check before confirming." : "{n} item matches your allergies. Please check before confirming.", { n: flagged })}
            </div>
          )}
          <div className="flex items-baseline justify-between border-t border-line pt-3"><span className="text-mute">{t("Total")}</span><span className="font-display text-4xl font-bold">{peso(total(s.cart))}</span></div>
          {error && <p role="alert" className="font-bold text-tomato">{error}</p>}
          {lostTable && <Link href="/" className="btn h-14 text-lg font-bold">{t("Pick my table again")}</Link>}
          <button className="btn btn-primary" disabled={!s.cart.length || busy || issues > 0} onClick={confirm}>{busy ? t("Sending…") : t("Confirm order")}</button>
          <Link href="/menu" className="btn h-14 text-lg">{t("Back to menu")}</Link>
        </aside>
      </main>
    </>
  );
}
