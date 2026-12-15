<script lang="ts">
	import { cn } from './utils.js';
	let { class: className }: { class?: string } = $props();
</script>

<div aria-hidden="true" class={cn('animate-shimmer rounded-md bg-[linear-gradient(90deg,var(--muted)_25%,var(--accent)_50%,var(--muted)_75%)] bg-[length:200%_100%]', className)}></div>
