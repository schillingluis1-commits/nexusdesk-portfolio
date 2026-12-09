import { ChangeDetectionStrategy, Component, OnInit, inject, input, output } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Contact, ContactRequest } from '../../core/api/api.types';

const orNull = (value: string): string | null => (value.trim() === '' ? null : value.trim());

/** Inline form for adding or editing a contact person. The parent does the saving. */
@Component({
  selector: 'app-contact-form',
  imports: [ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form class="form contact-form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <div class="grid-2">
        <div class="field">
          <label for="contact-first-name">First name</label>
          <input id="contact-first-name" formControlName="firstName" />
        </div>
        <div class="field">
          <label for="contact-last-name">Last name</label>
          <input id="contact-last-name" formControlName="lastName" required [attr.aria-invalid]="showError('lastName')" />
          @if (showError('lastName')) {
            <span class="field-error">Enter a last name.</span>
          }
        </div>
        <div class="field">
          <label for="contact-email">Email</label>
          <input id="contact-email" type="email" formControlName="email" [attr.aria-invalid]="showError('email')" />
          @if (showError('email')) {
            <span class="field-error">Enter a valid email address.</span>
          }
        </div>
        <div class="field">
          <label for="contact-phone">Phone</label>
          <input id="contact-phone" type="tel" formControlName="phone" />
        </div>
        <div class="field">
          <label for="contact-position">Position</label>
          <input id="contact-position" formControlName="position" placeholder="e.g. Head of Purchasing" />
        </div>
        <label class="checkbox">
          <input type="checkbox" formControlName="isPrimary" /> Primary contact
        </label>
      </div>
      <div class="actions">
        <button class="btn btn-primary" type="submit" [disabled]="busy()">{{ contact() ? 'Save contact' : 'Add contact' }}</button>
        <button class="btn btn-secondary" type="button" (click)="cancelled.emit()">Cancel</button>
      </div>
    </form>
  `,
  styles: `
    .contact-form {
      padding: var(--space-4);
      border: 1px solid var(--color-border);
      border-radius: var(--radius);
      background: var(--color-bg);
    }
    .checkbox {
      display: flex;
      align-items: center;
      gap: var(--space-2);
      align-self: end;
      padding-bottom: var(--space-2);
    }
  `,
})
export class ContactFormComponent implements OnInit {
  /** The contact to edit; absent when adding a new one. */
  readonly contact = input<Contact>();
  readonly busy = input(false);
  readonly saved = output<ContactRequest>();
  readonly cancelled = output();

  protected readonly form = inject(NonNullableFormBuilder).group({
    firstName: ['', Validators.maxLength(100)],
    lastName: ['', [Validators.required, Validators.maxLength(100)]],
    email: ['', [Validators.email, Validators.maxLength(256)]],
    phone: ['', Validators.maxLength(50)],
    position: ['', Validators.maxLength(100)],
    isPrimary: [false],
  });

  ngOnInit(): void {
    const contact = this.contact();
    if (contact) {
      this.form.reset({
        firstName: contact.firstName ?? '',
        lastName: contact.lastName,
        email: contact.email ?? '',
        phone: contact.phone ?? '',
        position: contact.position ?? '',
        isPrimary: contact.isPrimary,
      });
    }
  }

  protected showError(control: keyof typeof this.form.controls): boolean {
    const c = this.form.controls[control];
    return c.invalid && (c.touched || c.dirty);
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.saved.emit({
      firstName: orNull(v.firstName),
      lastName: v.lastName.trim(),
      email: orNull(v.email),
      phone: orNull(v.phone),
      position: orNull(v.position),
      isPrimary: v.isPrimary,
    });
  }
}
