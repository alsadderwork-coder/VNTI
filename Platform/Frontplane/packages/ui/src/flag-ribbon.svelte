<script lang="ts">
	import { cn } from './utils.js';

	/** ADR-077: a thin line in the country's flag colours (`--flag-ribbon`, set by brandingStyle). Decorative. */
	let { class: className, style }: { class?: string; style?: string } = $props();
</script>

<div aria-hidden="true" class={cn('h-1 w-full print:hidden', className)} style:background="var(--flag-ribbon)" {style}></div>
