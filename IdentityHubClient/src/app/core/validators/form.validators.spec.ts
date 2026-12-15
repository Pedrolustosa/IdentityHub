import { FormControl, FormGroup } from '@angular/forms';
import { differentFields, matchFields, strongPassword, trimmedLength } from './form.validators';

describe('form validators', () => {
  it.each(['alllower1', 'ALLUPPER1', 'NoDigitsHere'])(
    'strongPassword_WithWeakValue %s_IsInvalid',
    (value) => {
      expect(strongPassword(new FormControl(value))).toEqual({ weakPassword: true });
    },
  );

  it.each(['', 'Fake-Pass-1'])('strongPassword_WithValue "%s"_IsValid', (value) => {
    expect(strongPassword(new FormControl(value))).toBeNull();
  });

  it.each([
    ['same', 'same', null],
    ['one', 'two', { mismatch: true }],
  ])('matchFields_WithValues %s and %s_Returns %o', (a, b, expected) => {
    const group = new FormGroup({ a: new FormControl(a), b: new FormControl(b) });

    expect(matchFields('a', 'b')(group)).toEqual(expected);
  });

  it.each([
    ['same', 'same', { unchanged: true }],
    ['one', 'two', null],
    ['', '', null],
  ])('differentFields_WithValues "%s" and "%s"_Returns %o', (a, b, expected) => {
    const group = new FormGroup({ a: new FormControl(a), b: new FormControl(b) });

    expect(differentFields('a', 'b')(group)).toEqual(expected);
  });

  it.each([
    ['  ab  ', { trimmedLength: { min: 3, max: 5, actual: 2 } }],
    ['abcdef', { trimmedLength: { min: 3, max: 5, actual: 6 } }],
    [' abc ', null],
  ])('trimmedLength_WithValue "%s"_Returns %o', (value, expected) => {
    expect(trimmedLength(3, 5)(new FormControl(value))).toEqual(expected);
  });
});
