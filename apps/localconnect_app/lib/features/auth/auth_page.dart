import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import 'session.dart';

class AuthPage extends ConsumerStatefulWidget {
  const AuthPage({super.key});

  @override
  ConsumerState<AuthPage> createState() => _AuthPageState();
}

class _AuthPageState extends ConsumerState<AuthPage> {
  bool _register = false;

  @override
  Widget build(BuildContext context) {
    final session = ref.read(sessionProvider.notifier);
    return PageBody(
      title: _register ? 'Create your account' : 'Sign in',
      maxWidth: 460,
      children: [
        ApiForm(
          key: ValueKey(_register),
          submitLabel: _register ? 'Create account' : 'Sign in',
          fields: [
            if (_register) ...const [
              FieldSpec('role', 'I am a', initial: 'customer', required: true, choices: {
                'customer': 'Customer looking for local services',
                'business': 'Business owner',
              }),
              FieldSpec('displayName', 'Your name', required: true, autofill: AutofillHints.name),
              FieldSpec('phone', 'Phone (optional)', keyboard: TextInputType.phone, autofill: AutofillHints.telephoneNumber),
            ],
            const FieldSpec('email', 'Email', required: true, keyboard: TextInputType.emailAddress, autofill: AutofillHints.email),
            FieldSpec(
              'password',
              'Password',
              required: true,
              obscure: true,
              hint: _register ? 'At least 10 characters, with a letter and a number' : null,
              autofill: _register ? AutofillHints.newPassword : AutofillHints.password,
            ),
          ],
          onSubmit: (v) => _register ? session.register(v) : session.signIn(v['email']!, v['password']!),
        ),
        const SizedBox(height: 12),
        TextButton(
          onPressed: () => setState(() => _register = !_register),
          child: Text(_register ? 'I already have an account' : 'Create an account'),
        ),
      ],
    );
  }
}
