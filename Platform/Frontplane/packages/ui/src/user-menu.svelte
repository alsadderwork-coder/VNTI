<script lang="ts">
	import type { Snippet } from 'svelte';
	import { Popover } from 'bits-ui';

	/** The signed-in person in the header (ADR-046): name and role, then the caller's actions such as sign-out. */
	let { name, detail, label, children }: { name: string; detail?: string; label: string; children?: Snippet } = $props();
	let open = $state(false);
	const initials = $derived(
		name
			.split(/\s+/)
			.filter(Boolean)
			.slice(0, 2)
			.map((w) => w[0]!.toUpperCase())
			.join('') || 'U'
	);
</script>

<Popover.Root bind:open>
	<Popover.Trigger aria-label={label} title={label} class="inline-flex size-9 items-center justify-center rounded-full bg-sidebar-primary text-xs font-semibold text-sidebar-primary-foreground outline-none transition-opacity hover:opacity-90 focus-visible:ring-[3px] focus-visible:ring-ring/50">{initials}</Popover.Trigger>
	<Popover.Portal to="#overlays">
		<Popover.Content align="end" sideOffset={8} class="z-50 grid w-64 gap-3 rounded-lg border bg-popover p-3 text-popover-foreground shadow-lift outline-none animate-pop">
			<div class="grid min-w-0 px-1 leading-tight">
				<span class="truncate text-sm font-semibold"><bdi>{name}</bdi></span>
				{#if detail}<span class="truncate text-xs text-muted-foreground"><bdi>{detail}</bdi></span>{/if}
			</div>
			{@render children?.()}
		</Popover.Content>
	</Popover.Portal>
</Popover.Root>
