<script lang="ts">
	import type { Component } from 'svelte';
	import { cn } from './utils.js';

	/** A headline number (ADR-046). The server renders the real value, so it is right without scripts too. */
	let { label, value, hint, icon: Icon, tone = 'primary' }: { label: string; value: number | string; hint?: string; icon?: Component<{ class?: string }>; tone?: 'primary' | 'success' | 'warning' | 'info' | 'destructive' } = $props();

	const tones = {
		primary: 'bg-primary/10 text-primary',
		success: 'bg-success-subtle text-success',
		warning: 'bg-warning-subtle text-warning',
		info: 'bg-info-subtle text-info',
		destructive: 'bg-destructive/10 text-destructive'
	};
</script>

<div class="flex items-start justify-between gap-3 rounded-xl border bg-card p-4 shadow-soft sm:p-4">
	<div class="min-w-0">
		<div class="text-sm text-muted-foreground">{label}</div>
		<div class="mt-1 text-2xl font-semibold tracking-tight tabular-nums sm:text-3xl">{typeof value === 'number' ? value.toLocaleString('en') : value}</div>
		{#if hint}<div class="mt-1 text-xs text-muted-foreground">{hint}</div>{/if}
	</div>
	{#if Icon}<span class={cn('flex size-10 shrink-0 items-center justify-center rounded-lg', tones[tone])} aria-hidden="true"><Icon class="size-5" /></span>{/if}
</div>
