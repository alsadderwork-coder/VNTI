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

	/** Tab strip with a sliding pill; the caller shows the content for the bound value. */
	let { items, value = $bindable(items[0]?.value ?? ''), class: className }: { items: TabItem[]; value?: string; class?: string } = $props();
</script>

<Tabs.Root bind:value>
	<Tabs.List class={cn('inline-flex items-center gap-1 rounded-xl bg-muted p-1', className)}>
		{#each items as item (item.value)}
			{@const Icon = item.icon}
			<Tabs.Trigger
				value={item.value}
				class="inline-flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-sm font-medium text-muted-foreground transition-all duration-200 hover:text-foreground data-[state=active]:bg-card data-[state=active]:text-foreground data-[state=active]:shadow-soft">
				{#if Icon}<Icon class="size-4" />{/if}{item.label}
			</Tabs.Trigger>
		{/each}
	</Tabs.List>
</Tabs.Root>
