<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">{t('int.title')}</h1>
		<p class="text-sm text-muted-foreground">{t('int.description')}</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	{#each data.adapters as a (a.declaration.id)}
		{@const h = data.health[a.declaration.id]}
		<Card>
			<CardHeader>
				<div class="flex flex-wrap items-center justify-between gap-2">
					<CardTitle>{a.declaration.name}</CardTitle>
					<div class="flex gap-2">
						<Badge variant={a.enabled ? 'success' : 'destructive'}>{t(a.enabled ? 'int.on' : 'int.off')}</Badge>
						{#if h}<Badge variant={h.state === 'Up' ? 'success' : h.state === 'Down' ? 'destructive' : h.state === 'Degraded' ? 'warning' : 'secondary'}>{t(`dash.adapters.state.${h.state}`)}</Badge>{/if}
					</div>
				</div>
				<CardDescription>{t('int.current', { timeout: a.timeoutSeconds, source: t(a.overridden ? 'int.source.portal' : 'int.source.deployment') })}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-3 text-sm">
				{#if a.pending}
					{@const p = a.pending}
					<div class="rounded-md border p-3">
						<div class="font-medium">{t('int.pending', { state: t(p.enabled ? 'int.on' : 'int.off'), timeout: p.timeoutSeconds, when: when(p.proposedAt) })}</div>
						<div class="text-muted-foreground">{p.reason}</div>
						{#if p.proposedBy === data.me}
							<div class="mt-2 text-xs text-muted-foreground">{t('int.ownProposal')}</div>
						{:else}
							<form method="POST" action="?/decide" class="mt-2 flex flex-wrap items-end gap-2">
								<input type="hidden" name="change" value={p.id} />
								<Label class="grow">{t('int.note')}<Input name="note" maxlength={1000} /></Label>
								<Button type="submit" name="approve" value="true">{t('int.apply')}</Button>
								<Button type="submit" name="approve" value="false" variant="outline">{t('int.reject')}</Button>
							</form>
						{/if}
					</div>
				{:else}
					<form method="POST" action="?/propose" class="flex flex-wrap items-end gap-2">
						<input type="hidden" name="adapter" value={a.declaration.id} />
						<Label>{t('int.state')}
							<Select name="enabled" value={String(a.enabled)}>
								<option value="true">{t('int.on')}</option>
								<option value="false">{t('int.off')}</option>
							</Select>
						</Label>
						<Label>{t('int.timeout')}<Input name="timeout" type="number" min="1" max="120" value={String(a.timeoutSeconds)} class="w-24" /></Label>
						<Label class="grow">{t('int.reason')}<Input name="reason" required minlength={3} maxlength={1000} /></Label>
						<Button type="submit" variant="outline">{t('int.propose')}</Button>
					</form>
				{/if}
				{#if a.history.length}
					<details>
						<summary class="cursor-pointer text-xs text-muted-foreground">{t('int.history')}</summary>
						<ul class="mt-1 grid gap-1 text-xs">
							{#each a.history as c (c.id)}
								<li>{when(c.decidedAt)}: {t(`int.status.${c.status}`)}, {t(c.enabled ? 'int.on' : 'int.off')}, {c.timeoutSeconds} s. {c.reason}{c.decisionNote ? ` (${c.decisionNote})` : ''}</li>
							{/each}
						</ul>
					</details>
				{/if}
			</CardContent>
		</Card>
	{/each}
</div>
