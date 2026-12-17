<script lang="ts">
	import { Check, Clock, X, Hourglass } from '@lucide/svelte';
	import { cn } from '@vnti/ui/utils';

	/**
	 * One application as a journey (ADR-054): the first approval, then each chosen country, as stops on a line.
	 * A stop's colour follows its state; its label always says the state in words, so colour is never the only cue.
	 */
	let { stops }: { stops: { key: string; title: string; detail: string; state: 'done' | 'refused' | 'active' | 'waiting' }[] } = $props();
</script>

<ol class="relative grid gap-4 sm:auto-cols-fr sm:grid-flow-col sm:gap-2">
	{#each stops as stop, i (stop.key)}
		{@const Icon = stop.state === 'done' ? Check : stop.state === 'refused' ? X : stop.state === 'active' ? Clock : Hourglass}
		<li class="relative flex gap-3 sm:flex-col sm:gap-3">
			{#if i < stops.length - 1}
				<span aria-hidden="true" class={cn('absolute start-[1.1875rem] top-11 -bottom-4 w-0.5 sm:start-11 sm:end-1 sm:top-[1.1875rem] sm:bottom-auto sm:h-0.5 sm:w-auto', stop.state === 'done' ? 'bg-success/60' : 'bg-border')}></span>
			{/if}
			<span
				class={cn(
					'relative z-10 flex size-10 shrink-0 items-center justify-center rounded-full ring-4 ring-card',
					stop.state === 'done' && 'bg-success text-white',
					stop.state === 'refused' && 'bg-destructive text-white',
					stop.state === 'active' && 'bg-primary text-primary-foreground animate-pulse-ring',
					stop.state === 'waiting' && 'bg-muted text-muted-foreground'
				)}><Icon class="size-4.5" /></span>
			<div class="min-w-0 pt-1 sm:pt-0 sm:pe-3">
				<p class="text-sm leading-snug font-semibold">{stop.title}</p>
				<p class="text-xs text-muted-foreground">{stop.detail}</p>
			</div>
		</li>
	{/each}
</ol>
