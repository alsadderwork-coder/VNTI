<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { languageName as nameOf } from '@vnti/ui/content-languages';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { NotificationTemplateView } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const c = $derived(data.catalogue);
	const eventName = (key: string) => (key === 'default' ? t('notif.default') : status(key));
	const languageName = (code: string) => `${nameOf(code, page.data.locale)} (${code})`;
	let draft = $state({ eventKey: 'default', language: 'en', channel: 'email', subject: '', body: '' });
	$effect(() => {
		if (form?.error) draft = { eventKey: form.eventKey, language: form.language, channel: form.channel, subject: form.subject, body: form.body };
	});
	function edit(v: NotificationTemplateView) {
		draft = { eventKey: v.eventKey, language: v.language, channel: v.channel, subject: v.subject, body: v.body };
	}
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">{t('nav.notifications')}</h1>
		<p class="text-sm text-muted-foreground">{t('notif.description')}</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">{t('notif.event')}</th><th>{t('nav.language')}</th><th>{t('notif.channel')}</th><th>{t('prod.version')}</th><th>{t('notif.text')}</th><th></th></tr>
				</thead>
				<tbody>
					{#each c.current as v (v.id)}
						<tr class="border-t align-top">
							<td class="py-2">{eventName(v.eventKey)}</td>
							<td>{languageName(v.language)}</td>
							<td><Badge variant="outline">{v.channel}</Badge></td>
							<td>{v.templateVersion}<div class="text-xs text-muted-foreground">{v.createdBy}, {fmt.dateTime(v.createdAt)}</div></td>
							<td class="max-w-md" dir="auto"><div class="font-medium">{v.subject}</div><div class="whitespace-pre-line text-xs">{v.body}</div></td>
							<td><Button size="sm" variant="outline" onclick={() => edit(v)}>{t('notif.newVersion')}</Button></td>
						</tr>
					{:else}
						<tr><td colspan="6" class="py-6 text-center text-muted-foreground">{t('notif.none')}</td></tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>{t('notif.save.title')}</CardTitle>
			<CardDescription>{t('notif.save.description', { placeholders: c.placeholders.map((p) => `{${p}}`).join(' ') })}</CardDescription>
		</CardHeader>
		<CardContent>
			<form method="POST" action="?/save" class="grid gap-3">
				<div class="grid gap-3 sm:grid-cols-3">
					<Label>{t('notif.event')}<Select name="eventKey" bind:value={draft.eventKey}>{#each c.events as e (e)}<option value={e}>{eventName(e)}</option>{/each}</Select></Label>
					<Label>{t('nav.language')}<Select name="language" bind:value={draft.language}>{#each c.languages as l (l)}<option value={l}>{languageName(l)}</option>{/each}</Select></Label>
					<Label>{t('notif.channel')}<Select name="channel" bind:value={draft.channel}>{#each c.channels as ch (ch)}<option value={ch}>{ch}</option>{/each}</Select></Label>
				</div>
				<Label>{t('notif.subject')}<Input name="subject" required maxlength={200} bind:value={draft.subject} dir="auto" /></Label>
				<Label>{t('notif.body')}<Textarea name="body" required maxlength={4000} class="h-32" bind:value={draft.body} dir="auto" /></Label>
				<div><Button type="submit">{t('notif.save')}</Button></div>
			</form>
		</CardContent>
	</Card>
</div>
