<!--
	ADR-077 (Ahmad 24 December 2026): the waiting screen. A modal <dialog> sits in the browser's top layer, above every
	menu, dialog and toast whatever their z-index, and makes the rest of the page inert, so nothing can be pressed twice.
	The VNTI mark is alive in it: the V draws itself and the gold point travels its orbit, behind the V and in front again.

	It blocks at once but shows only after a moment, so a quick answer does not flash. A page change shows it only when
	the next page is slow. Place it once in the root layout, inside the element that carries the country's colours.
-->
<script lang="ts">
	import { navigating } from '$app/state';
	import { onDestroy } from 'svelte';
	import { busy } from './busy.js';

	let { t }: { t: (key: string) => string } = $props();

	const APPEAR = 150; // ms before it can be seen; the same as the animation delay below
	const STAY = 600; // once seen, it stays at least until here
	const SLOW_PAGE = 350;
	const LONG = 8000;

	const id = $props.id();
	let dialog = $state<HTMLDialogElement>();
	let open = $state(false);
	let long = $state(false);
	let slowPage = $state(false);
	let still = $state(false);
	let openedAt = 0;
	let closing: ReturnType<typeof setTimeout> | undefined;

	$effect(() => {
		if (!navigating.to) {
			slowPage = false;
			return;
		}
		const timer = setTimeout(() => (slowPage = true), SLOW_PAGE);
		return () => clearTimeout(timer);
	});

	const active = $derived($busy > 0 || slowPage);
	$effect(() => {
		if (active) show();
		else hide();
	});
	$effect(() => {
		if (!open) return;
		const timer = setTimeout(() => (long = true), LONG);
		return () => {
			clearTimeout(timer);
			long = false;
		};
	});

	// An open menu or dialog under the waiting screen closes itself on Escape or on a press outside it, and what the
	// person typed would be lost. The window hears an event first, so no listener below it does.
	const swallowed = ['keydown', 'pointerdown', 'mousedown', 'touchstart', 'click'] as const;
	function swallow(event: Event) {
		if (event.cancelable) event.preventDefault();
		event.stopImmediatePropagation();
	}
	$effect(() => {
		if (!open) return;
		for (const type of swallowed) window.addEventListener(type, swallow, { capture: true, passive: false });
		return () => {
			for (const type of swallowed) window.removeEventListener(type, swallow, { capture: true });
		};
	});

	function show() {
		clearTimeout(closing);
		if (!dialog || dialog.open) return;
		still = matchMedia('(prefers-reduced-motion: reduce)').matches;
		openedAt = performance.now();
		open = true;
		dialog.showModal();
	}

	function hide() {
		if (!dialog?.open) return;
		const shown = performance.now() - openedAt;
		const close = () => {
			open = false;
			dialog?.close();
		};
		if (shown < APPEAR || shown >= STAY) close();
		else closing = setTimeout(close, STAY - shown);
	}

	onDestroy(() => clearTimeout(closing));
</script>

<!-- Escape must not uncover the page while the work goes on. -->
<dialog
	bind:this={dialog}
	class="vnti-busy"
	aria-labelledby="{id}-title"
	aria-describedby="{id}-body"
	tabindex="-1"
	oncancel={(e) => e.preventDefault()}
	onclose={() => active && dialog && !dialog.open && dialog.showModal()}>
	{#if open}
		<div class="vnti-busy-card">
			<div class="vnti-busy-stage" aria-hidden="true">
				<span class="vnti-busy-ring"></span>
				<span class="vnti-busy-ring"></span>
				<svg viewBox="0 0 512 512" class="vnti-busy-mark">
					<defs>
						<linearGradient id="{id}-bg" x1="0" y1="0" x2="1" y2="1">
							<stop offset="0" stop-color="#0D2B5E" />
							<stop offset="0.55" stop-color="#1D4ED8" />
							<stop offset="1" stop-color="#0EA5E9" />
						</linearGradient>
						<path id="{id}-orbit" d="M70 262a186 86 0 1 0 372 0a186 86 0 1 0 -372 0" />
					</defs>
					<rect width="512" height="512" rx="116" fill="url(#{id}-bg)" />
					<g transform="rotate(-24 256 262)">
						<use href="#{id}-orbit" fill="none" stroke="#fff" stroke-opacity="0.28" stroke-width="14" />
						{#if !still}
							<!-- The far half of the orbit: drawn before the V, so the V hides it. -->
							<circle r="22" fill="#FBBF24">
								<animateMotion dur="2.4s" repeatCount="indefinite"><mpath href="#{id}-orbit" /></animateMotion>
								<animate attributeName="opacity" dur="2.4s" repeatCount="indefinite" calcMode="discrete" keyTimes="0;0.5" values="0;1" />
							</circle>
						{/if}
					</g>
					<path d="M146 180 L246 356 L374 146" fill="none" stroke="#fff" stroke-opacity="0.22" stroke-width="56" stroke-linecap="round" stroke-linejoin="round" />
					<path class="vnti-busy-v" d="M146 180 L246 356 L374 146" pathLength="100" fill="none" stroke="#fff" stroke-width="56" stroke-linecap="round" stroke-linejoin="round" />
					{#if still}
						<circle cx="414" cy="150" r="26" fill="#FBBF24" />
					{:else}
						<g transform="rotate(-24 256 262)">
							<circle r="28" fill="#FBBF24">
								<animateMotion dur="2.4s" repeatCount="indefinite"><mpath href="#{id}-orbit" /></animateMotion>
								<animate attributeName="opacity" dur="2.4s" repeatCount="indefinite" calcMode="discrete" keyTimes="0;0.5" values="1;0" />
							</circle>
						</g>
					{/if}
				</svg>
			</div>
			<p id="{id}-title" class="text-lg font-semibold tracking-tight">{t('ui.busy.title')}</p>
			<p id="{id}-body" class="text-sm text-pretty text-muted-foreground" aria-live="polite">{t(long ? 'ui.busy.long' : 'ui.busy.body')}</p>
			<span class="vnti-busy-track" aria-hidden="true"><span></span></span>
		</div>
	{/if}
</dialog>

<style>
	.vnti-busy {
		position: fixed;
		inset: 0;
		width: 100vw;
		height: 100dvh;
		max-width: none;
		max-height: none;
		margin: 0;
		padding: 1rem;
		border: 0;
		background: transparent;
		color: var(--foreground);
		cursor: progress;
		outline: none;
		overflow: hidden;
	}
	.vnti-busy[open] {
		display: grid;
		place-items: center;
	}
	.vnti-busy::backdrop {
		background: color-mix(in oklab, #071a3d 55%, transparent);
		backdrop-filter: blur(7px) saturate(1.1);
		-webkit-backdrop-filter: blur(7px) saturate(1.1);
		animation: busy-in 260ms 150ms ease-out both;
	}
	.vnti-busy-card {
		display: grid;
		justify-items: center;
		gap: 0.5rem;
		width: min(22rem, 100%);
		padding: 2rem 1.75rem 1.75rem;
		border: 1px solid var(--border);
		border-radius: 1.5rem;
		background: var(--popover);
		box-shadow: 0 30px 80px -20px rgb(2 8 23 / 0.55);
		text-align: center;
		animation: busy-card 420ms 150ms cubic-bezier(0.22, 1, 0.36, 1) both;
	}
	.vnti-busy-stage {
		position: relative;
		display: grid;
		place-items: center;
		width: 9rem;
		height: 9rem;
		margin-bottom: 0.5rem;
	}
	.vnti-busy-mark {
		width: 6.5rem;
		height: 6.5rem;
		border-radius: 1.5rem;
		box-shadow: 0 16px 36px -12px rgb(29 78 216 / 0.6);
		animation: busy-breathe 2.4s ease-in-out infinite;
	}
	.vnti-busy-v {
		stroke-dasharray: 100;
		animation: busy-draw 2.4s cubic-bezier(0.65, 0, 0.35, 1) infinite;
	}
	.vnti-busy-ring {
		position: absolute;
		width: 6.5rem;
		height: 6.5rem;
		border: 2px solid var(--primary);
		border-radius: 1.5rem;
		opacity: 0;
		animation: busy-ring 2.4s ease-out infinite;
	}
	.vnti-busy-ring + .vnti-busy-ring {
		border-color: var(--brand-accent);
		animation-delay: 1.2s;
	}
	/* The country's flag runs along the bottom. */
	.vnti-busy-track {
		position: relative;
		width: 100%;
		height: 0.3rem;
		margin-top: 0.75rem;
		overflow: hidden;
		border-radius: 999px;
		background: var(--secondary);
	}
	.vnti-busy-track > span {
		position: absolute;
		inset-block: 0;
		inset-inline-start: 0;
		width: 45%;
		border-radius: inherit;
		background: var(--flag-ribbon, linear-gradient(90deg, #1d4ed8, #0ea5e9, #fbbf24));
		animation: busy-run 1.6s ease-in-out infinite alternate;
	}
	@keyframes busy-in {
		from {
			opacity: 0;
		}
	}
	@keyframes busy-card {
		from {
			opacity: 0;
			transform: translateY(14px) scale(0.96);
		}
	}
	@keyframes busy-breathe {
		50% {
			transform: scale(1.035);
		}
	}
	@keyframes busy-draw {
		0% {
			stroke-dashoffset: 100;
		}
		45%,
		80% {
			stroke-dashoffset: 0;
			opacity: 1;
		}
		100% {
			stroke-dashoffset: 0;
			opacity: 0;
		}
	}
	@keyframes busy-ring {
		0% {
			opacity: 0.5;
			transform: scale(1);
		}
		100% {
			opacity: 0;
			transform: scale(1.4);
		}
	}
	@keyframes busy-run {
		from {
			inset-inline-start: 0;
		}
		to {
			inset-inline-start: 55%;
		}
	}
	@media (prefers-reduced-motion: reduce) {
		.vnti-busy::backdrop,
		.vnti-busy-card {
			animation-duration: 1ms;
		}
		.vnti-busy-mark,
		.vnti-busy-v,
		.vnti-busy-ring {
			animation: none;
		}
		.vnti-busy-track > span {
			width: 100%;
			animation: none;
		}
	}
</style>
