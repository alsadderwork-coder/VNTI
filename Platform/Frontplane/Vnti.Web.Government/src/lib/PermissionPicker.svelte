<script lang="ts">
	import { ChevronDown } from '@lucide/svelte';
	import { page } from '$app/state';
	import { cn } from '@vnti/ui/utils';
	import type { PermissionModule } from '#lib/access.js';
	import { i18n } from '#lib/i18n.js';

	/**
	 * Permissions grouped by module, with a "select all" per module (ADR-039, ADR-047). Used by the role editor and the
	 * integration client form. Posts one hidden field per chosen permission.
	 */
	let { modules, selected = $bindable([]), name = 'permission', startOpen = false }: { modules: PermissionModule[]; selected?: string[]; name?: string; startOpen?: boolean } = $props();

	const { t } = $derived(i18n(page.data.locale));
	const ar = $derived(page.data.locale === 'ar');
	let toggled = $state<Record<string, boolean>>({});
	const isOpen = (module: string) => toggled[module] ?? startOpen;
	const set = (codes: string[], on: boolean) => (selected = on ? [...new Set([...selected, ...codes])] : selected.filter((p) => !codes.includes(p)));
</script>

<div class="grid gap-2">
	{#each modules as m (m.code)}
		{@const codes = m.permissions.map((p) => p.code)}
		{@const count = codes.filter((c) => selected.includes(c)).length}
		<div class="overflow-hidden rounded-xl border">
			<div class="flex items-center gap-3 bg-muted/40 px-3 py-1">
				<button type="button" class="flex min-h-10 min-w-0 flex-1 items-center gap-2 text-start text-sm font-medium" onclick={() => (toggled[m.code] = !isOpen(m.code))} aria-expanded={isOpen(m.code)}>
					<ChevronDown class={cn('size-4 shrink-0 transition-transform', !isOpen(m.code) && 'ltr:-rotate-90 rtl:rotate-90')} />{ar ? m.ar : m.en}
					<span class="text-xs font-normal text-muted-foreground">{count}/{codes.length}</span>
				</button>
				<label class="flex min-h-10 items-center gap-2 text-xs">
					<input type="checkbox" checked={count === codes.length} indeterminate={count > 0 && count < codes.length} onchange={(e) => set(codes, e.currentTarget.checked)} />{t('roles.all')}<span class="sr-only">: {ar ? m.ar : m.en}</span>
				</label>
			</div>
			{#if isOpen(m.code)}
				<div class="grid gap-1.5 p-3 sm:grid-cols-2 animate-fade">
					{#each m.permissions as p (p.code)}
						<label class="flex items-start gap-2.5 rounded-md p-1 text-sm hover:bg-muted/60"><input type="checkbox" class="mt-0.5" checked={selected.includes(p.code)} onchange={(e) => set([p.code], e.currentTarget.checked)} /><span class="min-w-0"><span class="block">{ar ? p.ar : p.en}</span><code class="block text-[11px] break-all text-muted-foreground" dir="ltr">{p.code}</code></span></label>
					{/each}
				</div>
			{/if}
		</div>
	{/each}
	{#each selected as p (p)}<input type="hidden" {name} value={p} />{/each}
</div>
