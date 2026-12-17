<script lang="ts">
	import type { Snippet } from 'svelte';
	import { Tooltip } from 'bits-ui';

	/** Small hint on hover or focus. The trigger is rendered by the caller through the child snippet's props. */
	let { text, side = 'top', children }: { text: string; side?: 'top' | 'bottom' | 'left' | 'right'; children: Snippet<[Record<string, unknown>]> } = $props();
</script>

<Tooltip.Provider delayDuration={250}>
	<Tooltip.Root>
		<Tooltip.Trigger>
			{#snippet child({ props })}{@render children(props)}{/snippet}
		</Tooltip.Trigger>
		<Tooltip.Portal to="#overlays">
			<Tooltip.Content {side} sideOffset={6} class="z-50 rounded-md bg-foreground px-2 py-1 text-xs text-background shadow-soft animate-pop">{text}</Tooltip.Content>
		</Tooltip.Portal>
	</Tooltip.Root>
</Tooltip.Provider>
