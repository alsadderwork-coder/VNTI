<script lang="ts" module>
	import type { Component } from 'svelte';
	export interface TabItem {
		value: string;
		label: string;
		icon?: Component<{ class?: string }>;
	}
</script>

<script lang="ts">
	import { Tabs } from 'bits-ui';
	import { cn } from './utils.js';

	/** Tab strip; the caller shows the content for the bound value. Scrolls sideways in its own box when it does not fit. */
	let { items, value = $bindable(items[0]?.value ?? ''), class: className }: { items: TabItem[]; value?: string; class?: string } = $props();
</script>

<Tabs.Root bind:value class="min-w-0 overflow-x-auto">
	<Tabs.List class={cn('inline-flex items-center gap-1 rounded-lg border bg-card p-1', className)}>
		{#each items as item (item.value)}
			{@const Icon = item.icon}
			<Tabs.Trigger
				value={item.value}
				class="inline-flex min-h-9 items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium whitespace-nowrap text-muted-foreground transition-colors duration-200 hover:text-foreground data-[state=active]:bg-primary/10 data-[state=active]:text-primary md:min-h-8">
				{#if Icon}<Icon class="size-4" />{/if}{item.label}
			</Tabs.Trigger>
		{/each}
	</Tabs.List>
</Tabs.Root>
