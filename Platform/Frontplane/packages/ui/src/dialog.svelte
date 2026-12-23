<script lang="ts">
	import type { Snippet } from 'svelte';
	import { Dialog } from 'bits-ui';
	import { X } from '@lucide/svelte';
	import { cn } from './utils.js';

	/** Modal dialog on bits-ui (focus trap, Escape, scroll lock). Opens in the layout's #overlays, inside the country's branding. */
	let {
		open = $bindable(false),
		title,
		description,
		closeLabel = 'Close',
		class: className,
		children,
		footer
	}: { open?: boolean; title: string; description?: string; closeLabel?: string; class?: string; children?: Snippet; footer?: Snippet } = $props();
</script>

<Dialog.Root bind:open>
	<Dialog.Portal to="#overlays">
		<Dialog.Overlay class="fixed inset-0 z-50 bg-black/40 backdrop-blur-[2px] animate-fade" />
		<Dialog.Content
			class={cn('fixed start-1/2 top-1/2 z-50 grid max-h-[calc(100dvh-2rem)] w-[calc(100%-2rem)] max-w-lg -translate-y-1/2 gap-4 overflow-y-auto rounded-lg border bg-popover p-4 sm:p-5 text-popover-foreground shadow-lift ltr:-translate-x-1/2 rtl:translate-x-1/2', className)}>
			<div class="animate-pop grid gap-4">
				<div class="grid gap-1 pe-6">
					<Dialog.Title class="text-lg font-semibold">{title}</Dialog.Title>
					{#if description}<Dialog.Description class="text-sm text-muted-foreground">{description}</Dialog.Description>{/if}
				</div>
				{@render children?.()}
				{#if footer}<div class="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">{@render footer()}</div>{/if}
			</div>
			<Dialog.Close class="absolute end-3 top-3 rounded-md p-2 text-muted-foreground transition-colors hover:bg-accent hover:text-foreground" aria-label={closeLabel}><X class="size-4" /></Dialog.Close>
		</Dialog.Content>
	</Dialog.Portal>
</Dialog.Root>
