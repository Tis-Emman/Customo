"use client";
import { fetchBoard } from "@/lib/api";
import { useLive } from "@/lib/live";
import { RESTAURANT } from "@/lib/format";

// A screen for customers waiting at the counter: take-out numbers being prepared and ready to pick up.
export default function Pickup() {
  const { data, live } = useLive<{ preparing: number[]; ready: number[] }>(fetchBoard, "OrderStatus", 10000);
  return (
    <main className="flex min-h-screen flex-col bg-[#1E1A16] p-8 text-[#F5EDE0]">
      <div className="mb-6 flex items-center justify-between">
        <h1 className="font-display text-4xl font-bold">{RESTAURANT} · Take-out</h1>
        {!live && <span className="rounded-full bg-[#7A2E1B] px-4 py-2 font-bold">Reconnecting…</span>}
      </div>
      <div className="grid flex-1 gap-6 md:grid-cols-2">
        <section className="rounded-3xl bg-[#2B2621] p-6">
          <h2 className="mb-4 font-display text-3xl font-bold text-[#C9BBA6]">Preparing</h2>
          <div className="flex flex-wrap gap-4">
            {(data?.preparing ?? []).map((n) => <span key={n} className="font-display text-6xl font-bold text-[#C9BBA6]">#{n}</span>)}
          </div>
        </section>
        <section className="rounded-3xl bg-[#2F5D3A] p-6" aria-live="polite">
          <h2 className="mb-4 font-display text-3xl font-bold">Ready for pickup</h2>
          <div className="flex flex-wrap gap-4">
            {(data?.ready ?? []).map((n) => <span key={n} className="animate-pulse font-display text-7xl font-bold">#{n}</span>)}
          </div>
        </section>
      </div>
    </main>
  );
}
