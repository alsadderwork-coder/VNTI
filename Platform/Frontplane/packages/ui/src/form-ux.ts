import { startBusy } from './busy.js';

/**
 * ADR-059 (form behaviour in both portals). Installed once by the root layout, it works on every form without changes
 * to the pages:
 * - a red star after the label text of every required field;
 * - the browser's validation pop-ups are off (novalidate); on submit the form is checked here and each rejected field
 *   shows its message in the theme under the field, the first one is focused, and nothing is posted;
 * - a message goes away as soon as the field is right; the server's answer to a form (Alert formError) goes away as
 *   soon as something in that form is changed (ADR-077);
 * - while a form is on its way the page is covered by the waiting screen (ADR-077).
 * Server-side checks stay the authority; this only spares the traveller and the officer a round trip.
 */

type Messages = {
	required: string;
	email: string;
	url: string;
	number: string;
	tooShort: (n: number) => string;
	tooLong: (n: number) => string;
	min: (v: string) => string;
	max: (v: string) => string;
	pattern: string;
	step: string;
	choose: string;
	confirm: string;
	file: string;
	invalid: string;
};

const messages: Record<string, Messages> = {
	en: {
		required: 'This field is required.',
		email: 'Enter a valid email address.',
		url: 'Enter a valid web address.',
		number: 'Enter a number.',
		tooShort: (n) => `Enter at least ${n} characters.`,
		tooLong: (n) => `Enter at most ${n} characters.`,
		min: (v) => `Enter ${v} or more.`,
		max: (v) => `Enter ${v} or less.`,
		pattern: 'Use the format shown.',
		step: 'Enter an allowed value.',
		choose: 'Choose an option.',
		confirm: 'Tick this box to continue.',
		file: 'Choose a file.',
		invalid: 'Check this value.'
	},
	ar: {
		required: 'هذا الحقل مطلوب.',
		email: 'أدخل بريدًا إلكترونيًا صحيحًا.',
		url: 'أدخل عنوان ويب صحيحًا.',
		number: 'أدخل رقمًا.',
		tooShort: (n) => `أدخل ${n} أحرف على الأقل.`,
		tooLong: (n) => `أدخل ${n} حرفًا على الأكثر.`,
		min: (v) => `أدخل ${v} أو أكثر.`,
		max: (v) => `أدخل ${v} أو أقل.`,
		pattern: 'استخدم الصيغة المعروضة.',
		step: 'أدخل قيمة مسموحًا بها.',
		choose: 'اختر أحد الخيارات.',
		confirm: 'ضع علامة في هذا المربع للمتابعة.',
		file: 'اختر ملفًا.',
		invalid: 'تحقق من هذه القيمة.'
	}
};

type Field = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement;

const FIELD = 'input, select, textarea';

function texts(): Messages {
	const lang = (document.documentElement.lang || 'en').slice(0, 2);
	return messages[lang] ?? messages.en;
}

/** The message for a field the browser's constraint checks reject, in the page's language. */
export function fieldMessage(field: Field): string {
	const m = texts();
	const v = field.validity;
	const type = field instanceof HTMLInputElement ? field.type : field.tagName.toLowerCase();
	if (v.valueMissing) {
		if (type === 'checkbox') return m.confirm;
		if (type === 'radio' || type === 'select') return m.choose;
		if (type === 'file') return m.file;
		return m.required;
	}
	if (v.typeMismatch) return type === 'email' ? m.email : type === 'url' ? m.url : m.invalid;
	if (v.badInput) return type === 'number' ? m.number : m.invalid;
	if (v.tooShort) return m.tooShort((field as HTMLInputElement).minLength);
	if (v.tooLong) return m.tooLong((field as HTMLInputElement).maxLength);
	if (v.rangeUnderflow) return m.min((field as HTMLInputElement).min);
	if (v.rangeOverflow) return m.max((field as HTMLInputElement).max);
	if (v.patternMismatch) return field.title || m.pattern;
	if (v.stepMismatch) return m.step;
	if (v.customError) return field.validationMessage;
	return m.invalid;
}

function isCheckable(field: Field) {
	return field instanceof HTMLInputElement && (field.type === 'checkbox' || field.type === 'radio');
}

/** Where the message goes: at the end of the field's group ([data-field]), after a tick box's label, else after the field. */
function anchorOf(field: Field): Element {
	const group = field.closest('[data-field]');
	if (group) return group;
	if (isCheckable(field)) return field.closest('label') ?? field;
	return field;
}

function errorIdOf(field: Field) {
	if (!field.dataset.errorId) field.dataset.errorId = `vnti-err-${Math.random().toString(36).slice(2, 10)}`;
	return field.dataset.errorId;
}

export function showFieldError(field: Field, text: string) {
	clearFieldError(field);
	const id = errorIdOf(field);
	const note = document.createElement('p');
	note.className = 'vnti-field-error';
	note.id = id;
	note.setAttribute('role', 'alert');
	note.textContent = text;
	const anchor = anchorOf(field);
	// Inside a field group the message closes the group (under its hint); elsewhere it follows the field.
	if (anchor.hasAttribute('data-field')) anchor.append(note);
	else anchor.insertAdjacentElement('afterend', note);
	field.setAttribute('aria-invalid', 'true');
	const described = (field.getAttribute('aria-describedby') ?? '').split(' ').filter((x) => x && x !== id);
	field.setAttribute('aria-describedby', [...described, id].join(' '));
}

export function clearFieldError(field: Field) {
	const id = field.dataset.errorId;
	if (!id) return;
	document.getElementById(id)?.remove();
	field.removeAttribute('aria-invalid');
	const rest = (field.getAttribute('aria-describedby') ?? '').split(' ').filter((x) => x && x !== id);
	if (rest.length) field.setAttribute('aria-describedby', rest.join(' '));
	else field.removeAttribute('aria-describedby');
}

/** Checks every field of a form; shows the messages; returns false and focuses the first rejected field. */
export function checkForm(form: HTMLFormElement): boolean {
	let first: Field | null = null;
	const radios = new Set<string>();
	for (const element of Array.from(form.elements)) {
		if (!(element instanceof HTMLInputElement || element instanceof HTMLSelectElement || element instanceof HTMLTextAreaElement)) continue;
		if (element.disabled || element.type === 'hidden' || !element.willValidate) continue;
		if (element instanceof HTMLInputElement && element.type === 'radio') {
			if (radios.has(element.name)) continue;
			radios.add(element.name);
		}
		if (element.checkValidity()) {
			clearFieldError(element);
			continue;
		}
		showFieldError(element, fieldMessage(element));
		first ??= element;
	}
	if (first) {
		first.focus({ preventScroll: true });
		first.scrollIntoView({ block: 'center', behavior: 'smooth' });
		return false;
	}
	return true;
}

/** Puts the red star after the label text of a required field, once. */
function markRequired(root: ParentNode) {
	for (const field of Array.from(root.querySelectorAll<Field>(`${FIELD}`))) {
		const required = field.required && !(field instanceof HTMLInputElement && field.type === 'hidden');
		const label = field.closest('label') ?? (field.id ? document.querySelector<HTMLLabelElement>(`label[for="${CSS.escape(field.id)}"]`) : null);
		if (!label) continue;
		const star = label.querySelector(':scope > .vnti-req, :scope > * > .vnti-req');
		if (!required) {
			if (star && !label.querySelector(`${FIELD}:required`)) star.remove();
			continue;
		}
		if (star) continue;
		// After the label's leading text (or its first text element), before the field itself.
		const mark = document.createElement('span');
		mark.className = 'vnti-req';
		mark.setAttribute('aria-hidden', 'true');
		mark.textContent = '*';
		let anchor: ChildNode | null = null;
		for (const node of Array.from(label.childNodes)) {
			if (node.nodeType === Node.TEXT_NODE && node.textContent?.trim()) anchor = node;
			else if (node instanceof HTMLElement && !node.matches(FIELD) && !node.querySelector(FIELD) && node.textContent?.trim()) {
				if (!anchor) anchor = node;
				else break;
			} else if (node instanceof HTMLElement && (node.matches(FIELD) || node.querySelector(FIELD))) break;
		}
		if (!anchor) continue;
		if (anchor instanceof HTMLElement && !isCheckable(field)) anchor.append(mark);
		else if (anchor.nodeType === Node.TEXT_NODE && getComputedStyle(label).flexDirection.startsWith('column')) {
			// In a stacked label the text and the star would become two lines: keep them together in one line.
			const line = document.createElement('span');
			line.className = 'vnti-req-line';
			anchor.replaceWith(line);
			line.append(anchor, mark);
		} else anchor.after(mark);
	}
}

function prepareForms(root: ParentNode) {
	for (const form of Array.from(root.querySelectorAll('form'))) {
		if (!form.hasAttribute('data-native-validation')) form.noValidate = true;
	}
}

const FORM_ERROR = '[data-form-error]';

/**
 * Hides the server's refusal once the user corrects something it may be about: the message in the same card, one of the
 * same form outside any card, or one of the page that belongs to no form.
 */
function hideFormErrors(field: Element) {
	const form = field instanceof HTMLInputElement || field instanceof HTMLSelectElement || field instanceof HTMLTextAreaElement ? field.form : null;
	// A search or filter box corrects nothing.
	if (form && form.getAttribute('method')?.toLowerCase() !== 'post') return;
	for (const note of Array.from(document.querySelectorAll<HTMLElement>(FORM_ERROR))) {
		const card = note.closest('[data-slot="card"]');
		const owner = note.closest('form');
		if (card ? card.contains(field) : !owner || owner === form) note.hidden = true;
	}
}

/** Before a form is sent again: its answer may carry the same text, and that must be seen. */
function showFormErrors() {
	for (const note of Array.from(document.querySelectorAll<HTMLElement>(FORM_ERROR))) note.hidden = false;
}

/** Fields that stopped being wrong without an event of their own, such as one that is no longer required. */
function recheck() {
	for (const field of Array.from(document.querySelectorAll<Field>('[data-error-id][aria-invalid="true"]'))) {
		if (field.checkValidity()) clearFieldError(field);
	}
}

/** Installs the behaviour on the document; returns the function that removes it. */
export function installFormUx(): () => void {
	let pending = false;
	const refresh = () => {
		if (pending) return;
		pending = true;
		requestAnimationFrame(() => {
			pending = false;
			prepareForms(document);
			markRequired(document);
			recheck();
		});
	};
	refresh();
	const observer = new MutationObserver(refresh);
	observer.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['required'] });

	// Capture phase: runs before the form's own handlers (SvelteKit's enhance), so a rejected form posts nothing.
	const onSubmit = (event: Event) => {
		const form = event.target;
		if (!(form instanceof HTMLFormElement) || form.hasAttribute('data-native-validation')) return;
		const submitter = (event as SubmitEvent).submitter;
		if (submitter?.hasAttribute('formnovalidate')) return;
		if (!checkForm(form)) {
			event.preventDefault();
			event.stopImmediatePropagation();
			return;
		}
		showFormErrors();
	};
	// A form the browser posts itself (not one a page handles with script) shows that it is being sent, and a second click
	// does not send it again: that would drop the answer to the first, such as the move to the payment page.
	const sent = new Map<HTMLFormElement, () => void>();
	// Submit buttons that belong to the form by their form attribute, such as those of an action bar.
	const outside = (form: HTMLFormElement) => Array.from(form.elements).filter((b) => b instanceof HTMLButtonElement && b.type === 'submit' && !form.contains(b));
	const release = (form: HTMLFormElement) => {
		sent.get(form)?.();
		sent.delete(form);
		form.removeAttribute('aria-busy');
		outside(form).forEach((b) => b.removeAttribute('aria-busy'));
	};
	const onSending = (event: Event) => {
		const form = event.target;
		if (!(form instanceof HTMLFormElement) || event.defaultPrevented) return;
		// Read as attributes: a field called "method" would hide the form's property.
		if (form.getAttribute('method')?.toLowerCase() !== 'post' || (form.getAttribute('target') ?? '_self') !== '_self') return;
		if (sent.has(form)) {
			event.preventDefault();
			return;
		}
		sent.set(form, startBusy());
		form.setAttribute('aria-busy', 'true');
		outside(form).forEach((b) => b.setAttribute('aria-busy', 'true'));
		// The page normally leaves before this; a file download or a lost connection must not leave the form locked.
		setTimeout(() => release(form), 30_000);
	};
	const onPageShow = () => Array.from(sent.keys()).forEach(release);
	const onChange = (event: Event) => {
		const field = event.target;
		if (!(field instanceof HTMLInputElement || field instanceof HTMLSelectElement || field instanceof HTMLTextAreaElement)) return;
		if (event.isTrusted || event.type === 'change') hideFormErrors(field);
		// Only messages shown here; a field a page marks by itself is not ours.
		if (field.getAttribute('aria-invalid') !== 'true' || !field.dataset.errorId) return;
		if (field.checkValidity()) clearFieldError(field);
		else {
			// Still wrong, but perhaps for another reason: "required" must not stay under a value that is too short.
			const note = document.getElementById(field.dataset.errorId);
			const text = fieldMessage(field);
			if (note && note.textContent !== text) note.textContent = text;
		}
		if (field instanceof HTMLInputElement && field.type === 'radio' && field.form) {
			for (const other of Array.from(field.form.querySelectorAll<HTMLInputElement>(`input[type="radio"][name="${CSS.escape(field.name)}"]`))) clearFieldError(other);
		}
	};
	document.addEventListener('submit', onSubmit, true);
	window.addEventListener('submit', onSending);
	window.addEventListener('pageshow', onPageShow);
	document.addEventListener('input', onChange, true);
	document.addEventListener('change', onChange, true);
	return () => {
		observer.disconnect();
		document.removeEventListener('submit', onSubmit, true);
		window.removeEventListener('submit', onSending);
		window.removeEventListener('pageshow', onPageShow);
		document.removeEventListener('input', onChange, true);
		document.removeEventListener('change', onChange, true);
	};
}
