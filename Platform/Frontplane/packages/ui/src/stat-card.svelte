<script lang="ts">
	import type { Component } from 'svelte';
	import { onMount } from 'svelte';
	import { cn } from './utils.js';

	/** A headline number with a short count-up (ADR-038 motion; instant under reduced motion). */
	let { label, value, hint, icon: Icon, tone = 'primary' }: { label: string; value: number; hint?: string; icon?: Component<{ class?: string }>; tone?: 'primary' | 'success' | 'warning' | 'info' | 'destructive' } = $props();

	let shown = $state(0);
	onMount(() => {
		if (matchMedia('(prefers-reduced-motion: reduce)').matches || value === 0) {
			shown = value;
			return;
		}
		const start = performance.now();
		let frame = 0;
		const step = (now: number) => {
			const p = Math.min(1, (now - start) / 700);
			shown = Math.round(value * (1 - Math.pow(1 - p, 3)));
			if (p < 1) frame = requestAnimationFrame(step);
		};
		frame = requestAnimationFrame(step);
		return () => cancelAnimationFrame(frame);
	});
	$effect(() => {
		if (shown > value) shown = value;
	});
	const tones = {
		primary: 'bg-primary/10 text-primary',
		success: 'bg-success-subtle text-success',
		warning: 'bg-warning-subtle text-warning',
		info: 'bg-info-subtle text-info',
		destructive: 'bg-destructive/10 text-destructive'
	};
</script>

<div class="group rounded-2xl border bg-card p-5 shadow-soft transition-all duration-300 hover:-translate-y-0.5 hover:shadow-lift">
	<div class="flex items-center justify-between gap-3">
		<span class="text-sm text-muted-foreground">{label}</span>
		{#if Icon}<span class={cn('flex size-9 items-center justify-center rounded-lg transition-transform duration-300 group-hover:scale-110', tones[tone])}><Icon class="size-4" /></span>{/if}
	</div>
	<div class="mt-2 text-3xl font-semibold tabular-nums tracking-tight">{shown.toLocaleString()}</div>
	{#if hint}<div class="mt-1 text-xs text-muted-foreground">{hint}</div>{/if}
</div>
