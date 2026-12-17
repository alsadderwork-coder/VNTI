<script lang="ts">
	import type { Component, Snippet } from 'svelte';
	import { ArrowLeft } from '@lucide/svelte';
	import { cn } from '@vnti/ui/utils';

	/** Head of the editors (services, workflows, blocks, runs): like PageHeader, but the name can be edited in place. */
	let {
		backHref,
		backLabel,
		icon: Icon,
		name = $bindable(),
		nameLabel,
		editable = false,
		mono = false,
		onedit,
		detail,
		badges,
		actions
	}: {
		backHref: string;
		backLabel: string;
		icon: Component<{ class?: string }>;
		name: string;
		nameLabel?: string;
		editable?: boolean;
		mono?: boolean;
		onedit?: () => void;
		detail?: Snippet;
		badges?: Snippet;
		actions?: Snippet;
	} = $props();
</script>

<div class="brand-panel flex flex-col gap-3 rounded-panel px-4 py-4 sm:px-5 xl:flex-row xl:items-center">
	<div class="flex min-w-0 flex-1 items-start gap-3 sm:items-center">
		<a href={backHref} aria-label={backLabel} title={backLabel} class="mt-1 inline-flex size-9 shrink-0 items-center justify-center rounded-lg border bg-card text-muted-foreground transition-colors hover:bg-accent hover:text-foreground sm:mt-0"><ArrowLeft class="size-4 rtl:rotate-180" /></a>
		<span class="flex size-11 shrink-0 items-center justify-center rounded-xl bg-primary/10 text-primary" aria-hidden="true"><Icon class="size-5" /></span>
		<div class="grid min-w-0 flex-1 gap-0.5">
			<div class="flex flex-wrap items-center gap-x-3 gap-y-1">
				{#if editable}
					<input class="-ms-2 min-h-9 w-full rounded-lg border border-transparent bg-transparent px-2 text-lg font-semibold outline-none hover:border-border focus:border-ring focus:ring-[3px] focus:ring-ring/50 sm:w-96 sm:max-w-full sm:text-xl" bind:value={name} oninput={onedit} aria-label={nameLabel} />
				{:else}
					<h1 class={cn('min-w-0 text-lg leading-tight font-semibold break-words sm:text-xl', mono && 'font-mono')}><bdi>{name}</bdi></h1>
				{/if}
				{@render badges?.()}
			</div>
			{#if detail}<p class="text-xs break-words text-muted-foreground">{@render detail()}</p>{/if}
		</div>
	</div>
	{#if actions}<div class="flex flex-wrap items-center gap-2">{@render actions()}</div>{/if}
</div>
