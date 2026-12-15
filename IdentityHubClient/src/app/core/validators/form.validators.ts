import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

export const strongPassword: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const value = control.value as string;

  if (!value) {
    return null;
  }

  const valid = /[a-z]/.test(value) && /[A-Z]/.test(value) && /\d/.test(value);

  return valid ? null : { weakPassword: true };
};

export function matchFields(field: string, confirmField: string): ValidatorFn {
  return (group: AbstractControl): ValidationErrors | null => {
    const value = group.get(field)?.value;
    const confirm = group.get(confirmField)?.value;

    return value === confirm ? null : { mismatch: true };
  };
}

export function differentFields(field: string, otherField: string): ValidatorFn {
  return (group: AbstractControl): ValidationErrors | null => {
    const value = group.get(field)?.value;

    return value && value === group.get(otherField)?.value ? { unchanged: true } : null;
  };
}

export function trimmedLength(min: number, max: number): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const length = String(control.value ?? '').trim().length;
    return length < min || length > max ? { trimmedLength: { min, max, actual: length } } : null;
  };
}
