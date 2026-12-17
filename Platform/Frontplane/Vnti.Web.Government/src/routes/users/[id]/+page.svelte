<script lang="ts">
	import { inputClass } from '@vnti/ui/input.svelte';
	import { selectClass } from '@vnti/ui/select.svelte';
	import { textareaClass } from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import { enhance } from '$app/forms';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { KeyRound, ShieldCheck, ShieldX, Plus, SlidersHorizontal } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	const ar = $derived(page.data.locale === 'ar');
	const label = (code: string) => {
		for (const m of data.modules) {
			const p = m.permissions.find((x) => x.code === code);
			if (p) return ar ? p.ar : p.en;
		}
		return code;
	};
	const effective = $derived(new Set(data.access.effective));
	const fromRole = $derived(new Set(data.access.rolePermissions));
	const attrs = $derived(data.access.attributes);
	/** datetime-local wants local time without a zone. */
	const local = (iso?: string | null) => {
		if (!iso) return '';
		const d = new Date(iso);
		return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
	};
	const extraChoices = $derived(data.roles.filter((r) => r.code !== data.access.role && r.code !== 'country-admin'));
	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form?.done) toast.success(form.done);
	});
</script>

<div class="grid gap-6">
	<PageHeader title={data.user.displayName} subtitle={`${data.user.email} · ${data.access.role}`} icon={KeyRound} backHref="/users" backLabel={t('common.back')} />
	<Alert>{t('acc.lead')}</Alert>

	<div class="grid gap-4 lg:grid-cols-[minmax(0,1.2fr)_minmax(0,1fr)]">
		<Card class="p-4 sm:p-5">
			<h2 class="font-semibold">{t('acc.effective')}</h2>
			<div class="grid gap-3">
				{#each data.modules as m (m.code)}
					<div>
						<div class="mb-1 text-xs font-medium text-muted-foreground">{ar ? m.ar : m.en}</div>
						<div class="flex flex-wrap gap-1.5">
							{#each m.permissions as p (p.code)}
								{@const on = effective.has(p.code)}
								{@const changed = on !== fromRole.has(p.code)}
								<span class="inline-flex items-center gap-1 rounded-md border px-2 py-0.5 text-xs {on ? 'border-success/30 bg-success-subtle' : 'text-muted-foreground line-through opacity-60'} {changed ? 'ring-2 ring-warning/60' : ''}">
									{#if on}<ShieldCheck class="size-3" />{:else}<ShieldX class="size-3" />{/if}{ar ? p.ar : p.en}
								</span>
							{/each}
						</div>
					</div>
				{/each}
				<p class="text-xs text-muted-foreground">{t('acc.ringHelp')}</p>
			</div>
		</Card>

		<Card class="p-4 sm:p-5">
			<h2 class="font-semibold">{t('acc.add')}</h2>
			{#if data.self}
				<p class="text-sm text-muted-foreground">{t('acc.self')}</p>
			{:else}
				<form method="POST" action="?/add" use:enhance class="grid gap-4">
					<Label>{t('acc.permission')}
						<select name="permission" class={selectClass} required>
							{#each data.modules as m (m.code)}<optgroup label={ar ? m.ar : m.en}>{#each m.permissions as p (p.code)}<option value={p.code}>{ar ? p.ar : p.en}</option>{/each}</optgroup>{/each}
						</select>
					</Label>
					<div class="flex flex-wrap gap-x-5 gap-y-3 text-sm">
						<label class="flex items-center gap-2"><input type="radio" name="grant" value="true" checked />{t('acc.grant')}</label>
						<label class="flex items-center gap-2"><input type="radio" name="grant" value="false" />{t('acc.deny')}</label>
					</div>
					<div class="grid gap-4 sm:grid-cols-2">
						<Label>{t('acc.starts')}<input type="datetime-local" name="startsAt" class={inputClass} /></Label>
						<Label>{t('acc.ends')}<input type="datetime-local" name="endsAt" class={inputClass} /></Label>
					</div>
					<Label>{t('common.reason')}<textarea name="reason" required minlength="3" maxlength="500" class={textareaClass}></textarea></Label>
					<Button type="submit"><Plus class="size-4" />{t('acc.addButton')}</Button>
				</form>
			{/if}
		</Card>
	</div>

	{#if attrs?.supported}
		<!-- ADR-055: attribute rules (ABAC), after AMAN's user contexts. -->
		<Card class="p-4 sm:p-5">
			<h2 class="flex items-center gap-2 font-semibold"><SlidersHorizontal class="size-4 text-primary" />{t('abac.title')}</h2>
			<p class="text-sm text-muted-foreground">{t('abac.lead')}</p>
			{#if attrs.updatedBy}<p class="text-xs text-muted-foreground">{t('abac.updated', { by: data.updatedByName ?? attrs.updatedBy, at: attrs.updatedAt ? f.dateTime(attrs.updatedAt) : '' })}</p>{/if}
			{#if data.self}
				<p class="text-sm text-muted-foreground">{t('acc.self')}</p>
			{:else}
				<form method="POST" action="?/attributes" use:enhance={() => async ({ update }) => update({ reset: false })} class="grid gap-4">
					<fieldset class="grid gap-2">
						<legend class="text-sm font-medium">{t('abac.extraRoles')}</legend>
						<div class="flex flex-wrap gap-2">
							{#each extraChoices as r (r.code)}
								<label class="inline-flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-1.5 text-sm has-checked:border-primary has-checked:bg-primary/5">
									<input type="checkbox" name="extraRoles" value={r.code} checked={attrs.extraRoles.includes(r.code)} />{(ar ? r.nameAr : null) ?? r.name}
								</label>
							{/each}
						</div>
						<span class="text-xs text-muted-foreground">{t('abac.extraRolesHelp')}</span>
					</fieldset>
					<div class="grid gap-4 md:grid-cols-3">
						<Label>{t('abac.from')}<input type="datetime-local" name="accessFrom" class={inputClass} value={local(attrs.accessFrom)} /></Label>
						<Label>{t('abac.until')}<input type="datetime-local" name="accessUntil" class={inputClass} value={local(attrs.accessUntil)} /></Label>
						<Label>{t('abac.maxGrantRisk')}
							<select name="maxGrantRisk" class={selectClass} value={attrs.maxGrantRisk ?? ''}>
								<option value="">{t('abac.noLimit')}</option>
								{#each ['low', 'medium', 'high', 'critical'] as lv (lv)}<option value={lv}>{t(`risk.level.${lv}`)}</option>{/each}
							</select>
						</Label>
					</div>
					<Label>{t('abac.networks')}<textarea name="networks" rows="2" class="{textareaClass} font-mono" placeholder="203.0.113.0/24" value={attrs.networks.join('\n')}></textarea>
						<span class="font-normal text-muted-foreground">{t('abac.networksHelp')}</span>
					</Label>
					<Label>{t('common.reason')}<textarea name="reason" required minlength="3" maxlength="500" class={textareaClass}></textarea></Label>
					<Button type="submit" class="justify-self-start">{t('abac.save')}</Button>
				</form>
			{/if}
		</Card>
	{/if}

	<Card class="p-4 sm:p-5">
		<h2 class="font-semibold">{t('acc.exceptions')}</h2>
		{#if !data.access.overrides.length}<p class="text-sm text-muted-foreground">{t('acc.none')}</p>{/if}
		<div class="grid gap-2 stagger">
			{#each data.access.overrides as o (o.id)}
				<div class="flex flex-wrap items-center gap-2 rounded-lg border px-3 py-2 text-sm">
					<Badge variant={o.grant ? 'success' : 'destructive'}>{o.grant ? t('acc.grant') : t('acc.deny')}</Badge>
					<span class="font-medium">{label(o.permission)}</span>
					<span class="text-xs text-muted-foreground">{f.dateTime(o.startsAt)} <span class="inline-block rtl:rotate-180">→</span> {o.endsAt ? f.dateTime(o.endsAt) : t('acc.noEnd')}</span>
					{#if o.revokedAt}<Badge variant="secondary">{t('acc.revoked')}</Badge>{:else if o.activeNow}<Badge variant="success">{t('acc.activeNow')}</Badge>{:else}<Badge variant="outline">{t('acc.notActive')}</Badge>{/if}
					<span class="w-full text-xs text-muted-foreground">{o.reason} · {o.createdBy}</span>
					{#if !o.revokedAt}
						<form method="POST" action="?/revoke" use:enhance class="ms-auto"><input type="hidden" name="exception" value={o.id} /><Button size="sm" variant="outline" type="submit">{t('acc.revoke')}</Button></form>
					{/if}
				</div>
			{/each}
		</div>
	</Card>
</div>
