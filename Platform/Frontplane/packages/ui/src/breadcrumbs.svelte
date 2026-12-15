<script lang="ts">
	import { ChevronRight } from '@lucide/svelte';

	let { items }: { items: { label: string; href?: string }[] } = $props();
</script>

<nav aria-label="Breadcrumb" class="min-w-0">
	<ol class="flex min-w-0 items-center gap-1 text-sm text-muted-foreground">
		{#each items as item, i (i)}
			{#if i > 0}<li aria-hidden="true"><ChevronRight class="size-3.5 rtl:rotate-180" /></li>{/if}
			<li class="min-w-0 truncate">
				{#if item.href && i < items.length - 1}
					<a class="transition-colors hover:text-foreground" href={item.href}>{item.label}</a>
				{:else}
					<span class={i === items.length - 1 ? 'font-medium text-foreground' : ''} aria-current={i === items.length - 1 ? 'page' : undefined}>{item.label}</span>
				{/if}
			</li>
		{/each}
	</ol>
</nav>
