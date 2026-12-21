<script lang="ts">
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Card from '@vnti/ui/card.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import { pick } from '@vnti/ui/content-languages';
	import { toast } from 'svelte-sonner';
	import { ListTree, Plus, Pencil, Search, Download, Upload, CircleOff } from '@lucide/svelte';
	import { goto } from '$app/navigation';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { toDay, type LocalText, type LookupItem } from '#lib/lookups.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	const locale = $derived(page.data.locale as string);

	let query = $state('');
	let lookupOpen = $state(false);
	let renaming = $state(false);
	let itemOpen = $state(false);
	let editingItem = $state<LookupItem | null>(null);
	let importOpen = $state(false);

	const shown = $derived(
		data.lookups.filter((x) => {
			const q = query.trim().toLowerCase();
			return !q || x.code.includes(q) || Object.values(x.name).some((n) => n.toLowerCase().includes(q));
		})
	);
	const selected = $derived(data.selected);
	/** Languages other than English and Arabic stay as they are when the dialog saves. */
	const others = (text: LocalText | null | undefined) => JSON.stringify(Object.fromEntries(Object.entries(text ?? {}).filter(([k]) => k !== 'en' && k !== 'ar')));
	const nextSort = $derived(selected?.items.length ? Math.max(...selected.items.map((i) => i.sortIndex)) + 1 : 0);

	function statusOf(item: LookupItem) {
		if (item.active) return { label: t('lk.status.active'), variant: 'success' as const };
		return new Date(item.activeFrom) > new Date() && (!item.activeTo || new Date(item.activeTo) > new Date(item.activeFrom))
			? { label: t('lk.status.scheduled'), variant: 'secondary' as const }
			: { label: t('lk.status.retired'), variant: 'outline' as const };
	}

	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form && 'done' in form && form.done) {
			toast.success(form.done);
			if ('code' in form && form.code && form.code !== selected?.code) goto(`?code=${encodeURIComponent(form.code)}`, { invalidateAll: true });
		}
	});
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.lookups')} subtitle={t('lk.description')} icon={ListTree}>
		{#snippet actions()}
			<div class="flex flex-wrap gap-2">
				<Button size="sm" variant="outline" onclick={() => (importOpen = true)}><Upload class="size-4" />{t('lk.import.action')}</Button>
				{#if data.lookups.length}<a class={buttonClass('outline', 'sm')} href="/lookups/export" download><Download class="size-4" />{t('lk.exportAll')}</a>{/if}
				<Button size="sm" onclick={() => ((renaming = false), (lookupOpen = true))}><Plus class="size-4" />{t('lk.new')}</Button>
			</div>
		{/snippet}
	</PageHeader>

	{#if !data.lookups.length}
		<EmptyState icon={ListTree} title={t('lk.empty')} description={t('lk.emptyHelp')} />
	{:else}
		<div class="grid gap-6 lg:grid-cols-[18rem_minmax(0,1fr)]">
			<Card class="grid content-start gap-3 p-3">
				<div class="relative">
					<Search class="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
					<Input class="ps-9" type="search" bind:value={query} placeholder={t('lk.search')} aria-label={t('lk.search')} />
				</div>
				<nav class="grid gap-1" aria-label={t('nav.lookups')}>
					{#each shown as x (x.code)}
						<a
							href={`?code=${encodeURIComponent(x.code)}`}
							aria-current={selected?.code === x.code ? 'page' : undefined}
							class="flex items-center gap-3 rounded-lg px-3 py-2 text-sm transition-colors {selected?.code === x.code ? 'bg-primary/10 text-primary' : 'hover:bg-muted'}"
						>
							<span class="flex size-8 shrink-0 items-center justify-center rounded-md bg-primary/10 text-primary"><ListTree class="size-4" /></span>
							<span class="grid min-w-0">
								<span class="truncate font-medium">{pick(x.name, locale) ?? x.code}</span>
								<span class="truncate text-xs text-muted-foreground"><code dir="ltr">{x.code}</code> · {t('lk.activeCount', { active: x.activeItems, total: x.items })}</span>
							</span>
						</a>
					{:else}
						<p class="px-3 py-2 text-sm text-muted-foreground">{t('lk.noMatch')}</p>
					{/each}
				</nav>
			</Card>

			{#if selected}
				<section class="grid content-start gap-4">
					<Card class="flex flex-wrap items-start gap-4 p-4 sm:p-5">
						<div class="grid min-w-0 gap-1">
							<h2 class="text-lg font-semibold">{pick(selected.name, locale) ?? selected.code}</h2>
							<div class="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
								<code class="rounded bg-muted px-1.5" dir="ltr">{selected.code}</code>
								<span>{t('lk.updated', { by: selected.updatedBy, at: f.dateTime(selected.updatedAt) })}</span>
							</div>
							<div class="flex flex-wrap gap-1 pt-1">
								<span class="text-xs text-muted-foreground">{t('lk.usedBy')}</span>
								{#each selected.usedBy as u (u)}<Badge variant="secondary">{u}</Badge>{:else}<span class="text-xs text-muted-foreground">{t('lk.unused')}</span>{/each}
							</div>
						</div>
						<div class="ms-auto flex flex-wrap gap-2">
							<Button size="sm" variant="outline" onclick={() => ((renaming = true), (lookupOpen = true))}><Pencil class="size-4" />{t('lk.rename')}</Button>
							<a class={buttonClass('outline', 'sm')} href={`/lookups/export?codes=${encodeURIComponent(selected.code)}`} download><Download class="size-4" />{t('lk.export')}</a>
							<Button size="sm" onclick={() => ((editingItem = null), (itemOpen = true))}><Plus class="size-4" />{t('lk.addItem')}</Button>
						</div>
					</Card>
					<p class="text-xs text-muted-foreground">{t('lk.itemsHelp')}</p>
					<Table columns={[t('lk.order'), t('lk.itemCode'), t('lk.labelEn'), t('lk.labelAr'), t('lk.activeFrom'), t('lk.activeTo'), t('lk.status'), { label: t('frm.actions'), actions: true }]}>
						{#each selected.items as item (item.id)}
							{@const s = statusOf(item)}
							<tr class={item.active ? '' : 'text-muted-foreground'}>
								<td class="end">{item.sortIndex}</td>
								<td><code class="rounded bg-muted px-1.5 text-xs" dir="ltr">{item.code}</code></td>
								<td>{item.label.en ?? ''}</td>
								<td dir="rtl">{item.label.ar ?? ''}</td>
								<td class="text-xs">{toDay(item.activeFrom)}</td>
								<td class="text-xs">{item.activeTo ? toDay(item.activeTo, true) : t('lk.openEnded')}</td>
								<td><Badge variant={s.variant}>{s.label}</Badge></td>
								<td class="actions">
									<div class="flex justify-end gap-1">
										<Button size="sm" variant="ghost" aria-label={t('lk.editItem')} title={t('lk.editItem')} onclick={() => ((editingItem = item), (itemOpen = true))}><Pencil class="size-4" /></Button>
										{#if item.active}
											<form method="POST" action="?/retire">
												<input type="hidden" name="code" value={selected.code} /><input type="hidden" name="id" value={item.id} /><input type="hidden" name="name" value={pick(item.label, locale) ?? item.code} />
												<Button size="sm" variant="ghost" type="submit" aria-label={t('lk.retire')} title={t('lk.retire')}><CircleOff class="size-4" /></Button>
											</form>
										{/if}
									</div>
								</td>
							</tr>
						{:else}
							<tr><td colspan="8" class="text-center text-sm text-muted-foreground">{t('lk.noItems')}</td></tr>
						{/each}
					</Table>
				</section>
			{/if}
		</div>
	{/if}
</div>

<FormDialog bind:open={lookupOpen} title={renaming ? t('lk.rename') : t('lk.new')} description={renaming ? undefined : t('lk.newHelp')} action={renaming ? '?/rename' : '?/create'} hidden={renaming ? { code: selected?.code, nameOther: others(selected?.name) } : {}} submitLabel={t('common.save')} cancelLabel={t('common.cancel')}>
	{#if !renaming}
		<Label>{t('lk.code')}<span class="text-destructive">*</span><Input name="code" required pattern="[a-z][a-z0-9\-]{'{0,39}'}" maxlength={40} placeholder="purpose" class="font-mono" dir="ltr" /><span class="text-xs font-normal text-muted-foreground">{t('lk.codeHelp')}</span></Label>
	{/if}
	<Label>{t('lk.nameEn')}<span class="text-destructive">*</span><Input name="nameEn" required maxlength={100} value={renaming ? (selected?.name.en ?? '') : ''} /></Label>
	<Label>{t('lk.nameAr')}<Input name="nameAr" maxlength={100} dir="rtl" value={renaming ? (selected?.name.ar ?? '') : ''} /></Label>
</FormDialog>

{#if selected}
	<FormDialog bind:open={itemOpen} title={editingItem ? t('lk.editItem') : t('lk.addItem')} description={editingItem ? t('lk.editItemHelp') : undefined} action="?/saveItem" hidden={{ code: selected.code, id: editingItem?.id ?? '', labelOther: others(editingItem?.label) }} submitLabel={t('common.save')} cancelLabel={t('common.cancel')}>
		<Label>{t('lk.itemCode')}<span class="text-destructive">*</span><Input name="itemCode" required pattern="[A-Za-z0-9_\-]{'{1,40}'}" maxlength={40} readonly={!!editingItem} value={editingItem?.code ?? ''} class="font-mono" dir="ltr" /><span class="text-xs font-normal text-muted-foreground">{t('lk.itemCodeHelp')}</span></Label>
		<Label>{t('lk.labelEn')}<span class="text-destructive">*</span><Input name="labelEn" required maxlength={200} value={editingItem?.label.en ?? ''} /></Label>
		<Label>{t('lk.labelAr')}<Input name="labelAr" maxlength={200} dir="rtl" value={editingItem?.label.ar ?? ''} /></Label>
		<Label>{t('lk.order')}<Input name="sortIndex" type="number" min="0" max="10000" value={String(editingItem?.sortIndex ?? nextSort)} /><span class="text-xs font-normal text-muted-foreground">{t('lk.orderHelp')}</span></Label>
		<div class="grid gap-3 sm:grid-cols-2">
			<Label>{t('lk.activeFrom')}<Input name="activeFrom" type="date" value={editingItem ? toDay(editingItem.activeFrom) : ''} /></Label>
			<Label>{t('lk.activeTo')}<Input name="activeTo" type="date" value={editingItem?.activeTo ? toDay(editingItem.activeTo, true) : ''} /></Label>
		</div>
		<p class="text-xs text-muted-foreground">{t('lk.windowHelp')}</p>
	</FormDialog>
{/if}

<FormDialog bind:open={importOpen} title={t('lk.import.title')} description={t('lk.import.help')} action="?/import" enctype="multipart/form-data" submitLabel={t('lk.import.action')} cancelLabel={t('common.cancel')}>
	<Label>{t('lk.import.file')}<span class="text-destructive">*</span><Input name="file" type="file" accept="application/json,.json" required /></Label>
	<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="overwrite" class="mt-1" /><span>{t('lk.import.overwrite')}<span class="block text-xs text-muted-foreground">{t('lk.import.overwriteHelp')}</span></span></label>
</FormDialog>
