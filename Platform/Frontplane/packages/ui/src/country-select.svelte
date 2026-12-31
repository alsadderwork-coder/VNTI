<!--
	ADR-063 (walkthrough item 15): every country field is a searchable drop-down that posts the alpha-3 code under
	`name`. `scope` says which list it is, shown under the field: member countries only, or all countries.
	`locked` shows the value without letting it change (still posted), for a nationality set by the portal.
-->
<script lang="ts">
	import { tick } from 'svelte';
	import { Combobox } from 'bits-ui';
	import { Check, ChevronsUpDown, Lock } from '@lucide/svelte';
	import { cn } from './utils.js';
	import { inputClass } from './input.svelte';

	type Option = { code: string; label: string };

	let {
		name,
		value = $bindable(''),
		options,
		scope,
		scopeLabel,
		required = false,
		locked = false,
		disabled = false,
		placeholder = '',
		noResults = 'No match',
		showCode = true,
		extra,
		id,
		class: className
	}: {
		name: string;
		value?: string;
		options: Option[];
		scope?: 'members' | 'world';
		/** The hint under the field, in the page's language; defaults to an English one from `scope`. */
		scopeLabel?: string;
		required?: boolean;
		locked?: boolean;
		disabled?: boolean;
		placeholder?: string;
		noResults?: string;
		/** The code after the name; off for a list that is not of countries, such as cities. */
		showCode?: boolean;
		/** An option that stays at the end of the list whatever is searched, such as "not in the list". */
		extra?: Option;
		id?: string;
		class?: string;
	} = $props();

	let search = $state('');
	let posted = $state<HTMLInputElement>();
	// The field that posts the value changes without an event of its own; form-ux.ts clears its message on this one.
	async function chosen() {
		await tick();
		posted?.dispatchEvent(new Event('change', { bubbles: true }));
	}
	const items = $derived(options.map((o) => ({ value: o.code, label: showCode ? `${o.label} (${o.code})` : o.label })));
	const last = $derived(extra ? [{ value: extra.code, label: extra.label }] : []);
	const filtered = $derived([...(search === '' ? items : items.filter((i) => i.label.toLowerCase().includes(search.toLowerCase()))), ...last]);
	const selectedLabel = $derived([...items, ...last].find((i) => i.value === value)?.label ?? value);
	const hint = $derived(scopeLabel ?? (scope === 'members' ? 'Member countries only' : scope === 'world' ? 'All countries' : ''));
</script>

<span class={cn('relative grid gap-1', className)}>
	{#if locked}
		<span class={cn(inputClass, 'items-center justify-between gap-2 bg-muted/50')} {id}>
			<span class="truncate">{selectedLabel}</span>
			<Lock class="size-4 shrink-0 opacity-60" aria-hidden="true" />
		</span>
	{:else}
		<Combobox.Root
			type="single"
			items={filtered}
			bind:value={value as never}
			onValueChange={chosen}
			{disabled}
			inputValue={selectedLabel}
			onOpenChange={(o) => {
				if (!o) search = '';
			}}
		>
			<span class="relative block">
				<Combobox.Input
					{id}
					{placeholder}
					oninput={(e) => (search = e.currentTarget.value)}
					class={cn(inputClass, 'pe-9')}
					autocomplete="off"
				/>
				<Combobox.Trigger class="absolute end-2 top-1/2 -translate-y-1/2 text-muted-foreground" aria-label={placeholder || 'Open'}>
					<ChevronsUpDown class="size-4" />
				</Combobox.Trigger>
			</span>
			<Combobox.Portal to="#overlays">
				<Combobox.Content
					sideOffset={6}
					class="z-50 max-h-72 w-[var(--bits-combobox-anchor-width)] min-w-56 overflow-hidden rounded-lg border bg-popover p-1 text-popover-foreground shadow-lift outline-none animate-pop"
				>
					<Combobox.Viewport class="max-h-64 overflow-y-auto">
						{#each filtered as item (item.value)}
							<Combobox.Item
								value={item.value}
								label={item.label}
								class="flex cursor-default items-center justify-between gap-2 rounded-md px-2 py-1.5 text-sm outline-none select-none data-[highlighted]:bg-muted"
							>
								{#snippet children({ selected })}
									<span class="truncate">{item.label}</span>
									{#if selected}<Check class="size-4 shrink-0" />{/if}
								{/snippet}
							</Combobox.Item>
						{:else}
							<span class="block px-2 py-2 text-sm text-muted-foreground">{noResults}</span>
						{/each}
					</Combobox.Viewport>
				</Combobox.Content>
			</Combobox.Portal>
		</Combobox.Root>
	{/if}
	<!-- The value the form posts; a text input so the form checks of ADR-059 see `required`. -->
	<input bind:this={posted} class="pointer-events-none absolute inset-x-0 top-0 -z-10 h-9 opacity-0" tabindex="-1" aria-hidden="true" {name} {required} {value} {disabled} />
	{#if hint}<span class="text-xs font-normal text-muted-foreground">{hint}</span>{/if}
</span>
