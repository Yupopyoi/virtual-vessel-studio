"""Tests of bake_vrma's pure steps: python -I -m unittest discover -s tools/motion -v"""
import math
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bake_vrma  # noqa: E402


def turn_about_z(degrees):
    half = math.radians(degrees) / 2
    return (0.0, 0.0, math.sin(half), math.cos(half))


def angle(a, b):
    dot = abs(sum(x * y for x, y in zip(a, b)))
    return math.degrees(2 * math.acos(min(1.0, dot)))


class CutTests(unittest.TestCase):
    def test_the_stretch_between_the_times_is_left_out(self):
        rotations = [turn_about_z(i) for i in range(90)]
        result = bake_vrma.cut(rotations, 1.0, 2.0)
        self.assertEqual(60, len(result))
        self.assertEqual(rotations[:30], result[:30])
        self.assertEqual(rotations[66:], result[36:])

    def test_the_pose_before_the_cut_blends_into_the_movement_after_it(self):
        rotations = [turn_about_z(0)] * 30 + [turn_about_z(90)] * 60
        result = bake_vrma.cut(rotations, 0.5, 1.5)
        steps = [angle(result[i], result[i + 1]) for i in range(len(result) - 1)]
        self.assertLess(max(steps), 20.0)
        self.assertAlmostEqual(0.0, angle(result[-1], turn_about_z(90)), places=6)

    def test_a_cut_reaching_an_end_just_drops_the_frames(self):
        rotations = [turn_about_z(i) for i in range(30)]
        self.assertEqual(rotations[15:], bake_vrma.cut(rotations, 0.0, 0.5))
        self.assertEqual(rotations[:15], bake_vrma.cut(rotations, 0.5, 9.0))


if __name__ == '__main__':
    unittest.main()
