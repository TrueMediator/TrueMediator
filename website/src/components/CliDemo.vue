<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from "vue";

const command = "truemediator doctor -t Orders.slnx";
const duration = 9200;
const elapsed = ref(duration);
const playing = ref(false);
const paused = ref(false);
const reducedMotion = ref(false);
const demo = ref<HTMLElement>();
const finished = computed(() => elapsed.value >= duration);
const typedCommand = computed(() => command.slice(0, Math.floor(
  Math.min(1, Math.max(0, (elapsed.value - 450) / 2000)) * command.length,
)));
const checks = [
  { label: "Discover components", at: 3000 },
  { label: "Check registrations", at: 4600 },
  { label: "Trace dispatch calls", at: 6100 },
];
const status = computed(() => finished.value ? "Report ready" : paused.value ? "Paused" : "Analyzing locally");
let frame = 0;
let lastTime = 0;
let visible = false;
let started = false;
let observer: IntersectionObserver | undefined;
let preference: MediaQueryList | undefined;

function tick(time: number) {
  if (lastTime) elapsed.value = Math.min(duration, elapsed.value + time - lastTime);
  lastTime = time;
  if (finished.value) {
    playing.value = false;
    lastTime = 0;
    return;
  }
  frame = requestAnimationFrame(tick);
}

function syncPlayback() {
  cancelAnimationFrame(frame);
  lastTime = 0;
  playing.value = visible && !paused.value && !reducedMotion.value && !finished.value && !document.hidden;
  if (playing.value) frame = requestAnimationFrame(tick);
}

function replay() {
  if (reducedMotion.value) return;
  elapsed.value = 0;
  paused.value = false;
  started = true;
  syncPlayback();
}

function togglePause() {
  paused.value = !paused.value;
  syncPlayback();
}

function updatePreference() {
  reducedMotion.value = preference?.matches ?? false;
  if (reducedMotion.value) elapsed.value = duration;
  syncPlayback();
}

onMounted(() => {
  preference = window.matchMedia("(prefers-reduced-motion: reduce)");
  reducedMotion.value = preference.matches;
  if (!reducedMotion.value) elapsed.value = 0;
  preference.addEventListener("change", updatePreference);
  document.addEventListener("visibilitychange", syncPlayback);
  if ("IntersectionObserver" in window && demo.value) {
    observer = new IntersectionObserver(([entry]) => {
      visible = entry?.isIntersecting ?? false;
      if (visible && !started && !reducedMotion.value) {
        started = true;
        elapsed.value = 0;
      }
      syncPlayback();
    }, { threshold: 0.2 });
    observer.observe(demo.value);
  } else {
    visible = true;
    started = true;
    syncPlayback();
  }
});

onUnmounted(() => {
  cancelAnimationFrame(frame);
  observer?.disconnect();
  preference?.removeEventListener("change", updatePreference);
  document.removeEventListener("visibilitychange", syncPlayback);
});
</script>

<template>
  <figure ref="demo" class="cli-demo" aria-labelledby="cli-demo-caption">
    <div class="cli-terminal">
      <div class="cli-toolbar">
        <div class="cli-terminal-title">
          <span class="cli-terminal-icon" aria-hidden="true">&gt;_</span>
          <span>truemediator <span class="cli-title-divider">/</span> doctor</span>
        </div>
        <div class="cli-controls">
          <button
            type="button"
            :disabled="finished || reducedMotion"
            :aria-label="paused ? 'Resume CLI animation' : 'Pause CLI animation'"
            @click="togglePause"
          >
            <svg v-if="paused" width="12" height="12" viewBox="0 0 12 12" fill="currentColor" aria-hidden="true"><path d="M3 1.5 10 6l-7 4.5z" /></svg>
            <svg v-else width="12" height="12" viewBox="0 0 12 12" fill="currentColor" aria-hidden="true"><path d="M2 2h3v8H2zm5 0h3v8H7z" /></svg>
            <span>{{ paused ? "Resume" : "Pause" }}</span>
          </button>
          <button type="button" :disabled="reducedMotion" aria-label="Replay CLI animation" @click="replay">
            <svg width="13" height="13" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5" aria-hidden="true"><path d="M3 6a5.5 5.5 0 1 1-.25 4M3 2v4h4" /></svg>
            <span>Replay</span>
          </button>
        </div>
      </div>

      <div class="cli-screen" aria-hidden="true">
        <div class="cli-prompt">
          <span class="cli-prompt-symbol">❯</span>
          <code>{{ typedCommand }}<span class="cli-cursor" :class="{ 'is-typing': elapsed < 2450 && playing }"></span></code>
        </div>

        <div class="cli-checks">
          <div v-for="(check, index) in checks" :key="check.label" class="cli-check" :class="{ 'is-done': elapsed >= check.at }">
            <span class="cli-check-icon">{{ elapsed >= check.at ? "✓" : `0${index + 1}` }}</span>
            <span>{{ check.label }}</span>
          </div>
        </div>

        <div class="cli-report-heading cli-reveal" :class="{ 'is-visible': elapsed >= 3000 }">
          <span>TrueMediator Doctor</span>
          <span class="cli-component-count">3 projects <span>·</span> 12 requests <span>·</span> 11 handlers</span>
        </div>

        <div class="cli-finding cli-finding-error cli-reveal" :class="{ 'is-visible': elapsed >= 4600 }">
          <div class="cli-finding-heading">
            <span class="cli-severity">ERROR</span>
            <span class="cli-diagnostic-id">TM007</span>
            <span class="cli-confidence">confirmed</span>
          </div>
          <p>No registered handler for <strong>CreateOrder</strong>.</p>
          <div class="cli-source"><span>↳</span> src/Orders/CreateOrder.cs:8:22</div>
          <div class="cli-fix"><span>fix</span> Add a handler and include its assembly in registration.</div>
        </div>

        <div class="cli-finding cli-finding-warning cli-reveal" :class="{ 'is-visible': elapsed >= 6100 }">
          <div class="cli-finding-heading">
            <span class="cli-severity">WARNING</span>
            <span class="cli-diagnostic-id">TMD104</span>
            <span class="cli-confidence">potential</span>
          </div>
          <p>A <strong>Send</strong> call does not propagate cancellation.</p>
          <div class="cli-source"><span>↳</span> src/Orders/OrdersEndpoint.cs:42:16</div>
          <div class="cli-fix"><span>fix</span> Pass the operation’s cancellation token.</div>
        </div>

        <div class="cli-summary cli-reveal" :class="{ 'is-visible': elapsed >= 7800 }">
          <span><span class="cli-summary-error">1 error</span><span class="cli-summary-separator">/</span><span class="cli-summary-warning">1 warning</span></span>
          <span>Two findings. Clear next steps.</span>
        </div>
      </div>

      <div class="cli-terminal-footer">
        <span class="cli-demo-status"><span class="cli-status-dot" :class="{ 'is-playing': playing, 'is-finished': finished }" aria-hidden="true"></span>{{ status }}</span>
        <span class="cli-footer-detail">{{ finished ? "exit code 1" : "source stays on your machine" }}</span>
        <div class="cli-playback-progress" :style="{ transform: `scaleX(${elapsed / duration})` }" aria-hidden="true"></div>
      </div>
    </div>
    <figcaption id="cli-demo-caption">Illustrative doctor report <span aria-hidden="true">·</span> Static analysis. No application execution.</figcaption>
    <pre class="sr-only">Example: truemediator doctor -t Orders.slnx
3 projects, 12 requests, 11 handlers.
Error TM007, confirmed: No registered handler for CreateOrder at src/Orders/CreateOrder.cs:8:22.
Fix: Add a handler and include its assembly in registration.
Warning TMD104, potential: A Send call does not propagate cancellation at src/Orders/OrdersEndpoint.cs:42:16.
Fix: Pass the operation's cancellation token.
Summary: 1 error, 1 warning. Exit code 1.</pre>
  </figure>
</template>

<style scoped>
.cli-demo {
  width: 100%;
  max-width: 900px;
  margin: 0 auto;
}
.cli-terminal {
  overflow: hidden;
  border: 1px solid var(--line);
  border-radius: 12px;
  background: linear-gradient(155deg, #101d2d, #0c1725 70%);
  box-shadow: 0 24px 80px #0003, 0 0 70px #70b5ff08;
}
.cli-toolbar, .cli-terminal-title, .cli-controls, .cli-controls button,
.cli-finding-heading, .cli-terminal-footer, .cli-demo-status {
  display: flex;
  align-items: center;
}
.cli-toolbar {
  justify-content: space-between;
  flex-wrap: wrap;
  gap: 12px;
  padding: 16px 24px;
  border-bottom: 1px solid var(--line);
  background: #ffffff02;
}
.cli-terminal-title {
  gap: 12px;
  font: 12px ui-monospace, SFMono-Regular, Consolas, monospace;
  color: var(--text);
}
.cli-terminal-icon { color: var(--support); font-weight: 700; font-size: 16px; }
.cli-title-divider { color: var(--muted); margin-inline: 6px; }
.cli-controls { gap: 4px; }
.cli-controls button {
  gap: 6px;
  min-height: 32px;
  padding: 6px 9px;
  border: 1px solid transparent;
  border-radius: 4px;
  background: transparent;
  color: var(--muted);
  font-size: 11px;
}
.cli-controls button:hover:not(:disabled) { color: var(--text); background: var(--surface-raised); border-color: var(--line); }
.cli-controls button:disabled { opacity: 0.4; cursor: default; }
.cli-screen { padding: 30px 32px 26px; font: 12px/1.7 ui-monospace, SFMono-Regular, Consolas, monospace; }
.cli-prompt { display: flex; gap: 13px; min-height: 29px; font-size: clamp(12px, 2.4vw, 16px); }
.cli-prompt-symbol { color: var(--support); font-weight: 700; }
.cli-prompt code { overflow-wrap: anywhere; }
.cli-cursor { display: inline-block; width: 8px; height: 1.15em; margin-left: 4px; background: var(--support); vertical-align: -2px; opacity: 0; }
.cli-cursor.is-typing { opacity: 1; animation: cli-cursor-blink 0.85s steps(1) infinite; }
.cli-checks { display: flex; gap: 22px; flex-wrap: wrap; padding: 22px 0; margin-bottom: 24px; border-bottom: 1px solid var(--line); }
.cli-check { display: flex; align-items: center; gap: 8px; color: var(--muted); font-size: 10px; transition: color 0.3s; }
.cli-check-icon { display: inline-grid; place-items: center; width: 21px; height: 21px; border: 1px solid var(--line); border-radius: 50%; font-size: 9px; }
.cli-check.is-done { color: var(--support); }
.cli-check.is-done .cli-check-icon { background: #78ddd00d; border-color: #78ddd05c; }
.cli-reveal { opacity: 0; transform: translateY(5px); transition: opacity 0.4s ease, transform 0.4s ease; }
.cli-reveal.is-visible { opacity: 1; transform: translateY(0); }
.cli-report-heading { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 8px; margin-bottom: 16px; color: var(--text); font-size: 11px; }
.cli-component-count { color: var(--muted); font-size: 10px; }
.cli-component-count > span { margin-inline: 4px; color: #526d8d; }
.cli-finding { padding: 15px 18px; border-left: 2px solid; border-radius: 0 5px 5px 0; }
.cli-finding + .cli-finding { margin-top: 12px; }
.cli-finding-error { border-color: #ff939d; background: #ff939d06; }
.cli-finding-warning { border-color: #f0c880; background: #f0c88005; }
.cli-finding-heading { flex-wrap: wrap; gap: 10px; font-size: 10px; }
.cli-severity { font-size: 9px; font-weight: 650; letter-spacing: 0.6px; }
.cli-finding-error .cli-severity { color: #ff939d; }
.cli-finding-warning .cli-severity { color: #f0c880; }
.cli-diagnostic-id { color: var(--text); }
.cli-confidence { margin-left: auto; color: var(--muted); font-size: 9px; }
.cli-finding p { margin: 10px 0 5px; color: var(--text); }
.cli-finding strong { font-weight: 500; }
.cli-source { color: var(--muted); font-size: 10px; overflow-wrap: anywhere; }
.cli-source > span { color: #526d8d; margin-right: 5px; }
.cli-fix { margin-top: 10px; color: var(--muted); font-size: 10px; }
.cli-fix > span { margin-right: 8px; color: var(--support); }
.cli-summary { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 8px; margin-top: 24px; font-size: 11px; }
.cli-summary > :last-child { font-size: 10px; color: var(--muted); }
.cli-summary-error { color: #ff939d; }
.cli-summary-warning { color: #f0c880; }
.cli-summary-separator { margin-inline: 14px; color: #526d8d; }
.cli-terminal-footer { position: relative; flex-wrap: wrap; justify-content: space-between; gap: 10px; padding: 15px 24px; border-top: 1px solid var(--line); font: 10px ui-monospace, monospace; color: var(--muted); }
.cli-demo-status { gap: 8px; }
.cli-status-dot { width: 5px; height: 5px; border-radius: 50%; background: var(--accent); }
.cli-status-dot.is-playing { animation: cli-status-pulse 1.4s ease-in-out infinite; }
.cli-status-dot.is-finished { background: #f0c880; }
.cli-footer-detail { color: var(--muted); }
.cli-playback-progress { position: absolute; left: 0; bottom: 0; width: 100%; height: 2px; background: linear-gradient(90deg, var(--accent), var(--support)); transform-origin: left; }
figcaption { margin-top: 18px; text-align: center; font-size: 11px; line-height: 1.8; color: var(--muted); }
figcaption > span { margin-inline: 6px; }
@keyframes cli-cursor-blink { 50% { opacity: 0; } }
@keyframes cli-status-pulse { 50% { opacity: 0.35; } }
@media (max-width: 600px) {
  .cli-toolbar { padding: 12px 16px; gap: 8px; }
  .cli-terminal-title { font-size: 11px; gap: 8px; }
  .cli-controls button { min-height: 36px; padding-inline: 7px; }
  .cli-controls button span { display: none; }
  .cli-screen { padding: 23px 18px; }
  .cli-prompt { min-height: 45px; gap: 9px; }
  .cli-checks { gap: 9px 14px; margin-bottom: 20px; padding-top: 13px; }
  .cli-check { font-size: 9px; gap: 6px; }
  .cli-check-icon { width: 18px; height: 18px; font-size: 8px; }
  .cli-finding { padding: 14px 12px; }
  .cli-finding p { font-size: 11px; }
  .cli-terminal-footer { padding: 15px 18px; font-size: 9px; }
  .cli-footer-detail { font-size: 9px; }
}
@media (prefers-reduced-motion: reduce) {
  .cli-reveal, .cli-check { transition: none; }
  .cli-cursor, .cli-status-dot { animation: none; }
}
</style>
