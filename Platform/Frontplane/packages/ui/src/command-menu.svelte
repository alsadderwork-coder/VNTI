<script lang="ts" module>
	import type { Component } from 'svelte';
	export interface CommandItem {
		href: string;
		label: string;
		group?: string;
		icon?: Component<{ class?: string }>;
		keywords?: string[];
	}
</script>

<script lang="ts">
	import { Command, Dialog } from 'bits-ui';
	import { goto } from '$app/navigation';
	import { Search } from '@lucide/svelte';

	/** Ctrl+K / Cmd+K page finder (ADR-038). Navigation only: no record search. */
	let {
		items,
		open = $bindable(false),
		placeholder = 'Go to…',
		empty = 'Nothing found'
	}: { items: CommandItem[]; open?: boolean; placeholder?: string; empty?: string } = $props();

	const groups = $derived([...new Set(items.map((i) => i.group ?? ''))]);

	function onkeydown(e: KeyboardEvent) {
		if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
			e.preventDefault();
			open = !open;
		}
	}
	function go(href: string) {
		open = false;
		goto(href);
	}
</script>

<svelte:window {onkeydown} />

<Dialog.Root bind:open>
	<Dialog.Portal to="#overlays">
		<Dialog.Overlay class="fixed inset-0 z-50 bg-black/40 backdrop-blur-[2px] animate-fade" />
		<Dialog.Content class="fixed start-1/2 top-[15vh] z-50 w-[calc(100%-2rem)] max-w-xl overflow-hidden rounded-lg border bg-popover text-popover-foreground shadow-lift animate-pop ltr:-translate-x-1/2 rtl:translate-x-1/2">
			<Dialog.Title class="sr-only">{placeholder}</Dialog.Title>
			<Command.Root>
				<div class="flex items-center gap-2 border-b px-4">
					<Search class="size-4 text-muted-foreground" />
					<Command.Input class="h-12 w-full bg-transparent text-base md:text-sm outline-none placeholder:text-muted-foreground" {placeholder} />
					<kbd class="rounded border bg-muted px-1.5 py-0.5 font-mono text-[10px] text-muted-foreground">Esc</kbd>
				</div>
				<Command.List class="max-h-80 overflow-y-auto p-2">
					<Command.Viewport>
						<Command.Empty class="py-5 text-center text-sm text-muted-foreground">{empty}</Command.Empty>
						{#each groups as group (group)}
							<Command.Group>
								{#if group}<Command.GroupHeading class="px-2 pt-3 pb-1 text-[11px] font-semibold tracking-wider text-muted-foreground uppercase">{group}</Command.GroupHeading>{/if}
								<Command.GroupItems>
									{#each items.filter((i) => (i.group ?? '') === group) as item (item.href)}
										{@const Icon = item.icon}
										<Command.Item
											value={item.label}
											keywords={item.keywords ?? [item.href]}
											onSelect={() => go(item.href)}
											class="flex cursor-pointer items-center gap-3 rounded-lg px-2.5 py-2 text-sm transition-colors select-none data-selected:bg-primary/10 data-selected:text-primary">
											{#if Icon}<Icon class="size-4" />{/if}{item.label}
										</Command.Item>
									{/each}
								</Command.GroupItems>
							</Command.Group>
						{/each}
					</Command.Viewport>
				</Command.List>
			</Command.Root>
		</Dialog.Content>
	</Dialog.Portal>
</Dialog.Root>
