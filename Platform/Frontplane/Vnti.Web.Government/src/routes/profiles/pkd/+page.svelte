<script lang="ts">
	import { CloudDownload, FileUp, Plus, KeyRound, RefreshCw } from '@lucide/svelte';
	import { enhance } from '@vnti/ui/enhance';
	import Alert from '@vnti/ui/alert.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PkdSource } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	const o = $derived(data.overview);
	let adding = $state(false);
	let editing = $state<PkdSource | null>(null);
	let removing = $state<PkdSource | null>(null);
	let busy = $state<string | null>(null);
	let uploading = $state(false);
	const origin = (o: string) => t(`pkd.origin.${o}`);
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.profiles.pkd')} subtitle={t('pkd.description')} icon={CloudDownload}>
		{#snippet actions()}<Button onclick={() => (adding = true)}><Plus />{t('pkd.add')}</Button>{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if o.pendingApproval > 0}
		<Alert>
			{t('pkd.pending', { count: o.pendingApproval })}
			{#if data.canApprove}<a class="ms-1 font-medium underline" href="/profiles/trust-store">{t('pkd.openTrustStore')}</a>{:else}{' '}{t('pkd.askApprover')}{/if}
		</Alert>
	{/if}

	<div class="grid gap-4 lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
		<Card>
			<CardHeader icon={CloudDownload}><CardTitle>{t('pkd.sources')}</CardTitle></CardHeader>
			<CardContent class="grid gap-3">
				{#if o.sources.length === 0}<EmptyState title={t('pkd.sources.none')} description={t('pkd.sources.noneHint')} icon={CloudDownload} />{/if}
				{#each o.sources as s (s.id)}
					<div class="grid gap-2 rounded-lg border p-3">
						<div class="flex flex-wrap items-center justify-between gap-2">
							<div class="min-w-0">
								<p class="font-medium">{s.name}</p>
								<p class="font-mono text-xs break-all text-muted-foreground" dir="ltr">{s.url}</p>
							</div>
							<div class="flex flex-wrap gap-1">
								<Badge variant={s.enabled ? 'success' : 'outline'}>{s.enabled ? t('pkd.enabled') : t('pkd.disabled')}</Badge>
								<Badge variant="outline">{s.pullEveryHours > 0 ? t('pkd.every', { hours: s.pullEveryHours }) : t('pkd.manual')}</Badge>
							</div>
						</div>
						<p class="text-sm text-muted-foreground">{s.countries.length ? t('pkd.countries', { list: s.countries.join(', ') }) : t('pkd.allCountries')}</p>
						{#if s.lastPulledAt}
							<p class="text-sm" class:text-destructive={s.lastSucceeded === false}>{t('pkd.last', { when: f.dateTime(s.lastPulledAt), result: s.lastResult ?? '' })}</p>
						{:else}<p class="text-sm text-muted-foreground">{t('pkd.never')}</p>{/if}
						<div class="flex flex-wrap gap-2">
							<form method="POST" action="?/pull" use:enhance={() => { busy = s.id; return async ({ update }) => { await update(); busy = null; }; }}>
								<input type="hidden" name="id" value={s.id} />
								<Button type="submit" size="sm" disabled={busy !== null}><RefreshCw class={busy === s.id ? 'animate-spin' : ''} />{busy === s.id ? t('pkd.pulling') : t('pkd.pull')}</Button>
							</form>
							<Button size="sm" variant="outline" onclick={() => (editing = s)}>{t('pkd.edit')}</Button>
							<Button size="sm" variant="outline" class="border-destructive/40 text-destructive hover:border-destructive hover:bg-destructive/5" onclick={() => (removing = s)}>{t('pkd.remove')}</Button>
						</div>
					</div>
				{/each}
				<p class="text-xs text-muted-foreground">{o.allowedHosts.length ? t('pkd.hosts', { list: o.allowedHosts.join(', ') }) : t('pkd.noHosts')}</p>
			</CardContent>
		</Card>

		<Card>
			<CardHeader icon={FileUp}><CardTitle>{t('pkd.upload')}</CardTitle></CardHeader>
			<CardContent>
				<form method="POST" action="?/upload" enctype="multipart/form-data" class="grid gap-3" use:enhance={() => { uploading = true; return async ({ update }) => { await update(); uploading = false; }; }}>
					<p class="text-sm text-muted-foreground">{t('pkd.upload.description')}</p>
					<Label>{t('pkd.file')}<Input type="file" name="file" required accept=".ml,.ldif,.pem,.crt,.cer,.der,.crl,.p7b,.p7c,.bin" /></Label>
					<Label>{t('pkd.filter')}<Input name="countries" placeholder="JOR, JAM" class="uppercase" autocomplete="off" /></Label>
					<Button type="submit" disabled={uploading}><FileUp />{uploading ? t('pkd.uploading') : t('pkd.uploadSubmit')}</Button>
				</form>
			</CardContent>
		</Card>
	</div>

	<Card>
		<CardHeader icon={KeyRound}><CardTitle>{t('pkd.history')}</CardTitle></CardHeader>
		<CardContent>
			{#if o.runs.length === 0}<EmptyState title={t('pkd.history.none')} icon={KeyRound} />{:else}
				<div class="overflow-x-auto">
					<table class="w-full text-sm">
						<thead class="text-start text-xs text-muted-foreground uppercase">
							<tr><th class="p-2 text-start">{t('pkd.col.when')}</th><th class="p-2 text-start">{t('pkd.col.what')}</th><th class="p-2 text-start">{t('pkd.col.result')}</th><th class="p-2 text-start">{t('pkd.col.notes')}</th></tr>
						</thead>
						<tbody>
							{#each o.runs as r (r.id)}
								<tr class="border-t align-top">
									<td class="p-2 whitespace-nowrap">{f.dateTime(r.ranAt)}<div class="text-xs text-muted-foreground">{origin(r.origin)} · {r.actor}</div></td>
									<td class="p-2"><span dir="ltr">{r.label}</span></td>
									<td class="p-2">
										<Badge variant={r.succeeded ? 'success' : 'destructive'}>{r.succeeded ? t('pkd.ok') : t('pkd.fail')}</Badge>
										<div class="mt-1 text-xs text-muted-foreground">{t('pkd.counts', { read: r.certificates, staged: r.staged, duplicates: r.duplicates, skipped: r.skipped, crls: r.crlsApplied, ignored: r.crlsIgnored })}</div>
									</td>
									<td class="max-w-md p-2 text-xs break-words text-muted-foreground" dir="ltr">{[r.signers, r.problem].filter(Boolean).join(' · ')}</td>
								</tr>
							{/each}
						</tbody>
					</table>
				</div>
			{/if}
		</CardContent>
	</Card>
</div>

{#snippet sourceFields(s: PkdSource | null)}
	<Label>{t('pkd.name')}<Input name="name" required maxlength={120} value={s?.name ?? ''} placeholder="ICAO PKD master list" /></Label>
	<Label>{t('pkd.url')}<Input name="url" type="url" required value={s?.url ?? ''} placeholder="https://" dir="ltr" class="font-mono text-xs" /></Label>
	<Label>{t('pkd.filter')}<Input name="countries" value={s?.countries.join(', ') ?? ''} placeholder="JOR, JAM" class="uppercase" autocomplete="off" /></Label>
	<Label>{t('pkd.interval')}<Input name="pullEveryHours" type="number" min={0} max={720} value={s?.pullEveryHours ?? 24} /></Label>
	<label class="flex items-center gap-2 text-sm"><input type="checkbox" name="enabled" checked={s?.enabled ?? true} class="size-4" />{t('pkd.enabledLabel')}</label>
{/snippet}

<FormDialog bind:open={adding} title={t('pkd.add')} description={t('pkd.add.description')} action="?/add" submitLabel={t('pkd.save')} cancelLabel={t('ui.cancel')}>
	{@render sourceFields(null)}
</FormDialog>

<FormDialog bind:open={() => editing !== null, (v) => !v && (editing = null)} title={t('pkd.edit')} description={editing?.name} action="?/change" hidden={{ id: editing?.id }} submitLabel={t('pkd.save')} cancelLabel={t('ui.cancel')}>
	{@render sourceFields(editing)}
</FormDialog>

<FormDialog bind:open={() => removing !== null, (v) => !v && (removing = null)} title={t('pkd.remove')} description={removing?.name} action="?/remove" hidden={{ id: removing?.id }} submitLabel={t('pkd.remove')} cancelLabel={t('ui.cancel')} variant="destructive">
	<p class="text-sm text-muted-foreground">{t('pkd.remove.description')}</p>
</FormDialog>
