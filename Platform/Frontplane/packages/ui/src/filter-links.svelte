<script lang="ts">
	/** One-tap filters (ADR-046): a strip of links that scrolls in its own box when it does not fit. */
	let { items, label }: { items: { label: string; href: string; active: boolean }[]; label: string } = $props();
</script>

<nav aria-label={label} class="max-w-full overflow-x-auto rounded-lg border bg-card p-1 [scrollbar-width:thin]">
	<ul class="flex w-max gap-1">
		{#each items as item (item.href)}
			<li>
				<a
					href={item.href}
					aria-current={item.active ? 'true' : undefined}
					class={`inline-flex min-h-9 items-center rounded-md px-3 text-sm font-medium whitespace-nowrap transition-colors md:min-h-8 ${item.active ? 'bg-primary/10 text-primary' : 'text-muted-foreground hover:bg-muted hover:text-foreground'}`}>{item.label}</a>
			</li>
		{/each}
	</ul>
</nav>
