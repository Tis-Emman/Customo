"use client";
import { useEffect, useState } from "react";
import { fetchOrders, normalizeOrder, Order } from "./api";
import { connectHub } from "./live";

// A short two-tone chime for a new order (a third, higher note when it has allergies).
// Browsers only allow sound after someone has tapped the page once, so the first order may be silent.
let audio: AudioContext | null = null;
function chime(allergy: boolean) {
  try {
    audio ??= new AudioContext();
    if (audio.state === "suspended") void audio.resume();
    const notes = allergy ? [660, 880, 1320] : [660, 880];
    notes.forEach((f, i) => {
      const t = audio!.currentTime + i * 0.18;
      const osc = audio!.createOscillator();
      const gain = audio!.createGain();
      osc.frequency.value = f;
      gain.gain.setValueAtTime(0.0001, t);
      gain.gain.exponentialRampToValueAtTime(0.3, t + 0.02);
      gain.gain.exponentialRampToValueAtTime(0.0001, t + 0.16);
      osc.connect(gain).connect(audio!.destination);
      osc.start(t);
      osc.stop(t + 0.17);
    });
  } catch { /* no audio on this device */ }
}

// Loads recent orders, then listens for the SignalR events from the C# API.
export function useOrders() {
  const [orders, setOrders] = useState<Order[]>([]);
  const [live, setLive] = useState(false);

  useEffect(() => {
    let dead = false;
    let timer: ReturnType<typeof setTimeout>;
    const load = () => fetchOrders().then((o) => { if (!dead) setOrders(o); }).catch(() => {});

    // Unlock sound on the first tap anywhere on the kitchen screen
    const unlock = () => { audio ??= new AudioContext(); void audio.resume(); };
    window.addEventListener("pointerdown", unlock, { once: true });

    const conn = connectHub();

    conn.on("OrderSubmitted", (raw: Order) => {
      const o = normalizeOrder(raw);
      chime(o.needsAck);
      setOrders((prev) => (prev.some((x) => x.id === o.id) ? prev : [...prev, o]));
    });
    conn.on("OrderUpdated", (o: Order) => setOrders((prev) => prev.map((x) => (x.id === o.id ? normalizeOrder(o) : x))));
    conn.on("OrderCompleted", (id: number) => setOrders((prev) => prev.filter((x) => x.id !== id)));
    conn.on("TableCalled", () => chime(false));
    conn.on("OrderAcknowledged", (id: number) => setOrders((prev) => prev.map((x) => (x.id === id ? { ...x, acked: true } : x))));
    conn.onreconnecting(() => setLive(false));
    conn.onreconnected(() => { setLive(true); load(); });
    conn.onclose(() => setLive(false));

    const start = () => conn.start()
      .then(() => { if (!dead) { setLive(true); load(); } })
      .catch(() => { if (!dead) timer = setTimeout(start, 3000); });

    // Safety net: reload every 20 s and when the screen wakes up, so a missed live message can't hide an order
    const poll = setInterval(load, 20000);
    const onVisible = () => { if (document.visibilityState === "visible") load(); };
    document.addEventListener("visibilitychange", onVisible);

    load();
    // Start on the next tick: React dev mode mounts effects twice, and this skips the throwaway first connection
    timer = setTimeout(start, 0);
    return () => {
      dead = true; clearTimeout(timer); clearInterval(poll);
      document.removeEventListener("visibilitychange", onVisible);
      window.removeEventListener("pointerdown", unlock);
      conn.stop();
    };
  }, []);

  const dismiss = (id: number) => setOrders((prev) => prev.filter((x) => x.id !== id));
  const markAcked = (id: number) => setOrders((prev) => prev.map((x) => (x.id === id ? { ...x, acked: true } : x)));
  const markStatus = (id: number, status: Order["status"]) => setOrders((prev) => prev.map((x) => (x.id === id ? { ...x, status } : x)));
  return { orders, live, dismiss, markAcked, markStatus };
}
