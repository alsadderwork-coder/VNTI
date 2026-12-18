<script lang="ts">
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Input from '@vnti/ui/input.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import { pick } from '@vnti/ui/content-languages';
	import { toast } from 'svelte-sonner';
	import { FormInput, Plus, Pencil, Trash2, Search } from '@lucide/svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	let query = $state('');
	let removing = $state<string | null>(null);
	let removeOpen = $state(false);
	const shown = $derived(
		data.forms.filter((x) => {
			const q = query.trim().toLowerCase();
			return !q || x.code.toLowerCase().includes(q) || Object.values(x.name).some((n) => n.toLowerCase().includes(q));
		})
	);
	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form && 'done' in form && form.done) toast.success(form.done);
	});
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.forms')} subtitle={t('frm.description')} icon={FormInput}>
		{#snippet actions()}<a class={buttonClass('default', 'sm')} href="/forms/new"><Plus class="size-4" />{t('frm.new')}</a>{/snippet}
	</PageHeader>
	{#if !data.forms.length}
		<EmptyState icon={FormInput} title={t('frm.empty')} description={t('frm.emptyHelp')} />
	{:else}
		<div class="relative max-w-sm">
			<Search class="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
			<Input class="ps-9" type="search" bind:value={query} placeholder={t('frm.search')} aria-label={t('frm.search')} />
		</div>
		<Table columns={[t('frm.code'), t('case.name'), t('frm.fields'), t('frm.usedBy'), t('frm.updated'), { label: t('frm.actions'), actions: true }]}>
			{#each shown as x (x.code)}
				<tr>
					<td><code class="rounded bg-muted px-1.5 text-xs">{x.code}</code></td>
					<td>
						<div class="font-medium">{pick(x.name, page.data.locale) ?? x.code}</div>
						{#if x.description}<div class="text-xs text-muted-foreground">{x.description}</div>{/if}
					</td>
					<td class="end">{x.fields}</td>
					<td>
						{#each x.usedBy as u (u)}<Badge variant="secondary" class="me-1">{u}</Badge>{:else}<span class="text-xs text-muted-foreground">{t('frm.unused')}</span>{/each}
					</td>
					<td class="text-xs text-muted-foreground">{f.dateTime(x.updatedAt)}</td>
					<td class="actions">
						<div class="flex justify-end gap-1">
							<a class={buttonClass('ghost', 'sm')} href={`/forms/${x.code}`} aria-label={t('frm.edit')} title={t('frm.edit')}><Pencil class="size-4" /></a>
							<Button size="sm" variant="ghost" aria-label={t('frm.delete')} title={t('frm.delete')} onclick={() => ((removing = x.code), (removeOpen = true))}><Trash2 class="size-4" /></Button>
						</div>
					</td>
				</tr>
			{:else}
				<tr><td colspan="6" class="text-center text-sm text-muted-foreground">{t('frm.noMatch')}</td></tr>
			{/each}
		</Table>
	{/if}
</div>

<FormDialog bind:open={removeOpen} title={t('frm.delete')} description={t('frm.deleteHelp', { code: removing ?? '' })} action="?/delete" hidden={{ code: removing }} submitLabel={t('frm.delete')} cancelLabel={t('common.cancel')} variant="destructive" />
